// 小小桌宠 · 性能底座（纯逻辑，不碰 WPF / 网络，可直接单测）
// 1) LruCache：热缓存 + 条数/字节双上限 + 冷热淘汰，长动作可临时 Pin；
// 2) AdaptivePollGate：轮询动态间隔、失败退避、运行中不重入，防定时器堆积；
// 3) PromptFilter：只挑和当前这句话相关的记忆/最近历史，控制提示词体积；
// 4) MemoryLifecycle：沿用 7/15/30 天梯度，过期/超量/重复条目归档后移出活跃列表；
// 5) TempJanitor：按目录/后缀/最后写入时间清临时文件，不碰正在写的文件。

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace XiaoxiaoZhuochong
{
    // ------------------------------------------------------------ LRU 缓存

    internal sealed class LruCache<TKey, TValue>
    {
        private sealed class Node
        {
            public TKey Key;
            public TValue Value;
            public long Weight;
            public bool Pinned;
            public LinkedListNode<TKey> OrderNode;
        }

        private readonly object gate = new object();
        private readonly Dictionary<TKey, Node> map;
        private readonly HashSet<TKey> pinnedKeys;
        private readonly LinkedList<TKey> order = new LinkedList<TKey>();
        private readonly int maxCount;
        private readonly long maxWeight;
        private readonly Func<TKey, TValue, long> weigher;
        private long weight;

        public LruCache(int maxCount, long maxWeight, Func<TKey, TValue, long> weigher)
            : this(maxCount, maxWeight, weigher, EqualityComparer<TKey>.Default)
        {
        }

        public LruCache(int maxCount, long maxWeight, Func<TKey, TValue, long> weigher,
            IEqualityComparer<TKey> comparer)
        {
            this.maxCount = maxCount;
            this.maxWeight = maxWeight;
            this.weigher = weigher;
            map = new Dictionary<TKey, Node>(comparer ?? EqualityComparer<TKey>.Default);
            pinnedKeys = new HashSet<TKey>(comparer ?? EqualityComparer<TKey>.Default);
        }

        public int Count { get { lock (gate) return map.Count; } }
        public long Weight { get { lock (gate) return weight; } }
        public int PinnedCount
        {
            get
            {
                lock (gate)
                {
                    int n = 0;
                    foreach (Node node in map.Values) if (node.Pinned) n++;
                    return n;
                }
            }
        }

        public ICollection<TKey> Keys
        {
            get
            {
                lock (gate) return new List<TKey>(map.Keys);
            }
        }

        public bool ContainsKey(TKey key)
        {
            lock (gate) return map.ContainsKey(key);
        }

        public bool TryGetValue(TKey key, out TValue value)
        {
            lock (gate)
            {
                Node node;
                if (!map.TryGetValue(key, out node))
                {
                    value = default(TValue);
                    return false;
                }
                Touch(node);
                value = node.Value;
                return true;
            }
        }

        public TValue this[TKey key]
        {
            get
            {
                TValue value;
                if (TryGetValue(key, out value)) return value;
                throw new KeyNotFoundException(key == null ? "null" : key.ToString());
            }
            set { Add(key, value); }
        }

        public void Add(TKey key, TValue value)
        {
            if (key == null) throw new ArgumentNullException("key");
            lock (gate)
            {
                Node node;
                if (map.TryGetValue(key, out node))
                {
                    weight -= node.Weight;
                    node.Value = value;
                    node.Weight = WeightOf(key, value);
                    weight += node.Weight;
                    Touch(node);
                }
                else
                {
                    node = new Node();
                    node.Key = key;
                    node.Value = value;
                    node.Weight = WeightOf(key, value);
                    node.Pinned = pinnedKeys.Contains(key);
                    node.OrderNode = order.AddFirst(key);
                    map[key] = node;
                    weight += node.Weight;
                }
                TrimLocked();
            }
        }

        public bool Remove(TKey key)
        {
            lock (gate)
            {
                Node node;
                if (!map.TryGetValue(key, out node)) return false;
                RemoveLocked(node);
                return true;
            }
        }

        public void Clear()
        {
            lock (gate)
            {
                map.Clear();
                order.Clear();
                pinnedKeys.Clear();
                weight = 0;
            }
        }

        /// <summary>长动作需要整组帧时临时钉住，避免缓存上限把还没播的帧淘汰掉。</summary>
        public void Pin(IEnumerable<TKey> keys)
        {
            if (keys == null) return;
            lock (gate)
            {
                foreach (TKey key in keys)
                {
                    pinnedKeys.Add(key);
                    Node node;
                    if (map.TryGetValue(key, out node)) node.Pinned = true;
                }
            }
        }

        public void Unpin(IEnumerable<TKey> keys)
        {
            if (keys == null) return;
            lock (gate)
            {
                foreach (TKey key in keys)
                {
                    pinnedKeys.Remove(key);
                    Node node;
                    if (map.TryGetValue(key, out node)) node.Pinned = false;
                }
                TrimLocked();
            }
        }

        /// <summary>按最近最少使用顺序淘汰；全被 Pin 住时允许暂时超过上限。</summary>
        public int Trim()
        {
            lock (gate) return TrimLocked();
        }

        private int TrimLocked()
        {
            int removed = 0;
            while (map.Count > maxCount || (maxWeight > 0 && weight > maxWeight))
            {
                LinkedListNode<TKey> cursor = order.Last;
                while (cursor != null)
                {
                    Node node;
                    if (map.TryGetValue(cursor.Value, out node) && !node.Pinned) break;
                    cursor = cursor.Previous;
                }
                if (cursor == null) break;
                Node victim;
                if (!map.TryGetValue(cursor.Value, out victim)) break;
                RemoveLocked(victim);
                removed++;
            }
            return removed;
        }

        private void Touch(Node node)
        {
            if (node.OrderNode == null) return;
            if (node.OrderNode != order.First)
            {
                order.Remove(node.OrderNode);
                node.OrderNode = order.AddFirst(node.Key);
            }
        }

        private void RemoveLocked(Node node)
        {
            map.Remove(node.Key);
            pinnedKeys.Remove(node.Key);
            if (node.OrderNode != null)
            {
                order.Remove(node.OrderNode);
                node.OrderNode = null;
            }
            weight -= node.Weight;
            if (weight < 0) weight = 0;
        }

        private long WeightOf(TKey key, TValue value)
        {
            if (weigher == null) return 1;
            try
            {
                long w = weigher(key, value);
                return w < 0 ? 0 : w;
            }
            catch { return 0; }
        }
    }

    // ------------------------------------------------------------ 自适应轮询

    internal sealed class AdaptivePollGate
    {
        private readonly int minIntervalMs;
        private readonly int maxIntervalMs;
        private readonly int baseIntervalMs;
        private int currentIntervalMs;
        private bool running;
        private DateTime nextAt = DateTime.MinValue;

        public AdaptivePollGate(int minMs, int maxMs, int baseMs)
        {
            if (minMs < 100) minMs = 100;
            if (maxMs < minMs) maxMs = minMs;
            if (baseMs < minMs) baseMs = minMs;
            if (baseMs > maxMs) baseMs = maxMs;
            minIntervalMs = minMs;
            maxIntervalMs = maxMs;
            baseIntervalMs = baseMs;
            currentIntervalMs = baseMs;
        }

        public int CurrentIntervalMs { get { return currentIntervalMs; } }
        public int MinIntervalMs { get { return minIntervalMs; } }
        public int MaxIntervalMs { get { return maxIntervalMs; } }
        public bool IsRunning { get { return running; } }
        public DateTime NextAt { get { return nextAt; } }

        /// <summary>到点且上一轮没跑完才返回 true；调用方必须配对 End。</summary>
        public bool TryBegin(DateTime now)
        {
            if (running) return false;
            if (nextAt != DateTime.MinValue && now < nextAt) return false;
            running = true;
            return true;
        }

        /// <summary>成功后按本轮耗时/积压缓慢拉长；失败指数退避，最长 max 秒。</summary>
        public void End(DateTime now, bool success, double elapsedMs, int backlog)
        {
            running = false;
            if (!success)
            {
                int next = Math.Max(baseIntervalMs * 2, currentIntervalMs * 2);
                if (next > maxIntervalMs) next = maxIntervalMs;
                currentIntervalMs = next;
            }
            else
            {
                double load = Math.Max(0.0, elapsedMs) * 1.5;
                if (backlog > 0) load += Math.Min(30000.0, backlog * 1000.0);
                int target = (int)Math.Round(baseIntervalMs + Math.Min(30000.0, load));
                if (target < minIntervalMs) target = minIntervalMs;
                if (target > maxIntervalMs) target = maxIntervalMs;
                // 慢降快升：一轮忙不会立刻把间隔顶满，连续忙才会逐步退让。
                currentIntervalMs = (int)Math.Round(currentIntervalMs * 0.65 + target * 0.35);
                if (currentIntervalMs < minIntervalMs) currentIntervalMs = minIntervalMs;
                if (currentIntervalMs > maxIntervalMs) currentIntervalMs = maxIntervalMs;
            }
            nextAt = now.AddMilliseconds(currentIntervalMs);
        }

        public void Reset()
        {
            running = false;
            nextAt = DateTime.MinValue;
            currentIntervalMs = baseIntervalMs;
        }
    }

    // ------------------------------------------------------------ 提示词过滤

    internal static class PromptFilter
    {
        /// <summary>只取最近 maxTurns 轮，并按字符预算从新到旧截断；开头落单的 assistant 丢掉。</summary>
        public static ChatTurn[] TrimHistory(ChatTurn[] all, int maxTurns, int maxChars)
        {
            if (all == null || all.Length == 0) return new ChatTurn[0];
            if (maxTurns < 0) maxTurns = 0;
            if (maxChars < 0) maxChars = 0;
            int start = Math.Max(0, all.Length - maxTurns);
            List<ChatTurn> picked = new List<ChatTurn>();
            int used = 0;
            for (int i = all.Length - 1; i >= start; i--)
            {
                ChatTurn t = all[i];
                if (t == null || string.IsNullOrEmpty(t.Content)) continue;
                int len = t.Content.Length;
                if (maxChars > 0 && used + len > maxChars && picked.Count >= 2) break;
                picked.Insert(0, t);
                used += len;
            }
            while (picked.Count > 0 && picked[0].Role != "user") picked.RemoveAt(0);
            return picked.ToArray();
        }

        /// <summary>从 active 记忆里按“和这句话的相关度 + 梯度 + 次数”挑一小撮，避免把 80 条全塞进提示词。</summary>
        public static ChatMemory[] SelectMemories(IList<ChatMemory> all, string userText,
            int maxCount, int maxChars)
        {
            List<ChatMemory> active = new List<ChatMemory>();
            List<ChatMemory> forgotten = new List<ChatMemory>();
            if (all == null) return active.ToArray();
            if (maxCount <= 0) maxCount = 12;
            if (maxChars <= 0) maxChars = 480;
            string userNorm = Normalize(userText);
            DateTime now = DateTime.Now;
            for (int i = 0; i < all.Count; i++)
            {
                ChatMemory m = all[i];
                if (m == null || string.IsNullOrEmpty(m.Text)) continue;
                if (m.Tier == ChatPersona.TierForgotten) forgotten.Add(m);
                else active.Add(m);
            }

            List<KeyValuePair<ChatMemory, int>> scored = new List<KeyValuePair<ChatMemory, int>>();
            for (int i = 0; i < active.Count; i++)
            {
                ChatMemory m = active[i];
                string textNorm = Normalize(m.Text);
                int score = ChatPersona.MemoryPriority(m, now) + Math.Min(30, m.Mentions * 3);
                if (userNorm.Length >= 2 && textNorm.Length >= 2)
                {
                    if (userNorm.IndexOf(textNorm, StringComparison.Ordinal) >= 0) score += 160;
                    else if (textNorm.IndexOf(userNorm, StringComparison.Ordinal) >= 0) score += 80;
                    else score += CommonBigrams(userNorm, textNorm) * 8;
                }
                scored.Add(new KeyValuePair<ChatMemory, int>(m, score));
            }
            scored.Sort(delegate(KeyValuePair<ChatMemory, int> a, KeyValuePair<ChatMemory, int> b)
            {
                if (a.Value != b.Value) return b.Value.CompareTo(a.Value);
                return string.Compare(b.Key.LastSeen, a.Key.LastSeen, StringComparison.Ordinal);
            });

            List<ChatMemory> picked = new List<ChatMemory>();
            int used = 0;
            int forgottenSlots = Math.Min(4, forgotten.Count);
            int activeLimit = maxCount - forgottenSlots;
            if (activeLimit < 1) activeLimit = 1;
            for (int i = 0; i < scored.Count && picked.Count < activeLimit; i++)
            {
                ChatMemory m = scored[i].Key;
                int need = string.IsNullOrEmpty(m.Text) ? 0 : m.Text.Length;
                if (picked.Count > 0 && used + need > maxChars) break;
                picked.Add(m);
                used += need;
            }
            // 给“隐约记得”留最多 4 个位置，保持原来可被想起的行为；近期优先。
            forgotten.Sort(delegate(ChatMemory a, ChatMemory b)
            {
                return string.Compare(b.LastSeen, a.LastSeen, StringComparison.Ordinal);
            });
            for (int i = 0; i < forgotten.Count && picked.Count < maxCount; i++)
            {
                ChatMemory m = forgotten[i];
                int need = string.IsNullOrEmpty(m.Text) ? 0 : m.Text.Length;
                if (picked.Count > 0 && used + need > maxChars) break;
                picked.Add(m);
                used += need;
            }
            return picked.ToArray();
        }

        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = char.ToLowerInvariant(s[i]);
                if (char.IsLetterOrDigit(c)) sb.Append(c);
            }
            return sb.ToString();
        }

        private static int CommonBigrams(string a, string b)
        {
            if (a.Length < 2 || b.Length < 2) return 0;
            HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < a.Length; i++) set.Add(a.Substring(i, 2));
            int n = 0;
            for (int i = 0; i + 1 < b.Length; i++)
                if (set.Contains(b.Substring(i, 2))) n++;
            return n;
        }
    }

    // ------------------------------------------------------------ 记忆生命周期

    internal sealed class MemoryArchiveItem
    {
        public string Reason;
        public ChatMemory Memory;
        public MemoryArchiveItem(string reason, ChatMemory memory)
        {
            Reason = reason;
            Memory = memory;
        }
    }

    internal static class MemoryLifecycle
    {
        public const int DefaultForgottenKeep = 4;
        public const int DefaultForgottenRetentionDays = 30;
        public const int ArchiveMaxLines = 400;

        /// <summary>
        /// 推进 7/15/30 天梯度，然后：遗忘超过 30 天删除；遗忘超过 4 条按最旧归档；
        /// 近似重复合并；总条数超上限按优先级/时间淘汰。所有移出项通过 archived 返回，交给落盘归档。
        /// </summary>
        public static List<ChatMemory> Maintain(IList<ChatMemory> source, DateTime now,
            int forgottenKeep, int forgottenRetentionDays, int maxCount,
            out List<MemoryArchiveItem> archived)
        {
            archived = new List<MemoryArchiveItem>();
            List<ChatMemory> list = new List<ChatMemory>();
            if (source != null)
            {
                for (int i = 0; i < source.Count; i++)
                {
                    ChatMemory m = source[i];
                    if (m == null || string.IsNullOrEmpty(m.Text)) continue;
                    ChatPersona.AdvanceMemory(m, now);
                    list.Add(m);
                }
            }
            if (forgottenKeep < 0) forgottenKeep = DefaultForgottenKeep;
            if (forgottenRetentionDays <= 0) forgottenRetentionDays = DefaultForgottenRetentionDays;
            if (maxCount <= 0) maxCount = ChatPersona.MaxMemories;

            // 1) 遗忘太久：先归档再删活跃。
            for (int i = list.Count - 1; i >= 0; i--)
            {
                ChatMemory m = list[i];
                if (m.Tier != ChatPersona.TierForgotten) continue;
                if (ChatPersona.AgeDays(m.LastSeen, now) < forgottenRetentionDays) continue;
                archived.Add(new MemoryArchiveItem("遗忘满" + forgottenRetentionDays + "天", m));
                list.RemoveAt(i);
            }

            // 2) 遗忘池只留最近 4 条，其余归档，保证“还能隐约想起”的窗口，同时不让它无限涨。
            List<ChatMemory> forgotten = new List<ChatMemory>();
            for (int i = 0; i < list.Count; i++)
                if (list[i].Tier == ChatPersona.TierForgotten) forgotten.Add(list[i]);
            if (forgotten.Count > forgottenKeep)
            {
                forgotten.Sort(delegate(ChatMemory a, ChatMemory b)
                {
                    return string.Compare(a.LastSeen, b.LastSeen, StringComparison.Ordinal);
                });
                int drop = forgotten.Count - forgottenKeep;
                for (int i = 0; i < drop; i++)
                {
                    ChatMemory m = forgotten[i];
                    archived.Add(new MemoryArchiveItem("遗忘池超过" + forgottenKeep + "条", m));
                    list.Remove(m);
                }
            }

            // 3) 去重压缩：完全同文 / 包含关系的近似重复合并；重复项归档留痕。
            for (int i = 0; i < list.Count; i++)
            {
                ChatMemory keep = list[i];
                for (int j = list.Count - 1; j > i; j--)
                {
                    ChatMemory other = list[j];
                    if (!IsSameOrContained(keep.Text, other.Text)) continue;
                    ChatMemory absorb = ChooseBetter(keep, other);
                    if (absorb != keep)
                    {
                        // 保证 i 位置还是保留下来的那条
                        list[i] = absorb;
                        keep = absorb;
                    }
                    MergeFields(keep, other);
                    archived.Add(new MemoryArchiveItem("重复压缩", other));
                    list.RemoveAt(j);
                }
            }

            // 4) 总条数上限：先淘汰优先级最低、LastSeen 最旧的。
            while (list.Count > maxCount)
            {
                int victim = 0;
                int low = ChatPersona.MemoryPriority(list[0], now);
                for (int i = 1; i < list.Count; i++)
                {
                    int p = ChatPersona.MemoryPriority(list[i], now);
                    if (p < low)
                    {
                        victim = i;
                        low = p;
                    }
                    else if (p == low && string.Compare(list[i].LastSeen, list[victim].LastSeen,
                        StringComparison.Ordinal) < 0)
                    {
                        victim = i;
                    }
                }
                archived.Add(new MemoryArchiveItem("超过记忆上限" + maxCount, list[victim]));
                list.RemoveAt(victim);
            }
            return list;
        }

        public static string FormatArchiveLine(MemoryArchiveItem item, DateTime now)
        {
            if (item == null || item.Memory == null) return "";
            string reason = (item.Reason ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
            return DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\t" + reason + "\t"
                + ChatPersona.FormatMemoryLine(item.Memory);
        }

        /// <summary>归档文件自身也做去重和行数上限，防止“只归档不清理”把磁盘吃满。</summary>
        public static int CompactArchiveLines(IList<string> oldLines, int maxLines)
        {
            if (oldLines == null) return 0;
            if (maxLines <= 0) maxLines = ArchiveMaxLines;
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            List<string> kept = new List<string>();
            for (int i = oldLines.Count - 1; i >= 0 && kept.Count < maxLines; i--)
            {
                string line = oldLines[i];
                if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;
                string[] parts = line.Split('\t');
                string key = parts.Length >= 3 ? parts[parts.Length - 1] : line;
                if (!seen.Add(key)) continue;
                kept.Add(line);
            }
            kept.Reverse();
            oldLines.Clear();
            for (int i = 0; i < kept.Count; i++) oldLines.Add(kept[i]);
            return kept.Count;
        }

        private static bool IsSameOrContained(string a, string b)
        {
            string x = PromptFilter.Normalize(a);
            string y = PromptFilter.Normalize(b);
            if (x.Length < 2 || y.Length < 2) return false;
            if (x == y) return true;
            string small = x.Length <= y.Length ? x : y;
            string big = x.Length <= y.Length ? y : x;
            return big.IndexOf(small, StringComparison.Ordinal) >= 0
                && small.Length * 100 >= big.Length * 70;
        }

        private static ChatMemory ChooseBetter(ChatMemory a, ChatMemory b)
        {
            int pa = ChatPersona.MemoryPriority(a, DateTime.Now);
            int pb = ChatPersona.MemoryPriority(b, DateTime.Now);
            if (pa != pb) return pa > pb ? a : b;
            return (a.Text ?? "").Length >= (b.Text ?? "").Length ? a : b;
        }

        private static void MergeFields(ChatMemory keep, ChatMemory other)
        {
            if (keep == null || other == null) return;
            if (string.IsNullOrEmpty(keep.FirstSeen) || string.Compare(other.FirstSeen, keep.FirstSeen,
                StringComparison.Ordinal) < 0) keep.FirstSeen = other.FirstSeen;
            if (string.Compare(other.LastSeen, keep.LastSeen, StringComparison.Ordinal) > 0)
            {
                keep.LastSeen = other.LastSeen;
                keep.Time = other.Time;
            }
            if (other.Mentions > keep.Mentions) keep.Mentions = other.Mentions;
            if ((other.Text ?? "").Length > (keep.Text ?? "").Length) keep.Text = other.Text;
        }
    }

    // ------------------------------------------------------------ 异步文本落盘

    /// <summary>
    /// 单写线程 + FIFO：聊天记录追加不再在 UI 线程碰磁盘；需要读改写（压缩/清理）前调用 Flush。
    /// 只用 .NET 4.x 自带的 Thread/AutoResetEvent，避免引入 Task 调度抖动。
    /// </summary>
    internal sealed class AsyncTextFileWriter : IDisposable
    {
        private sealed class Work
        {
            public string Path;
            public string Text;
            public ManualResetEvent Done;
        }

        private readonly object gate = new object();
        private readonly Queue<Work> queue = new Queue<Work>();
        private readonly AutoResetEvent signal = new AutoResetEvent(false);
        private readonly Thread worker;
        private readonly Action<string> onError;
        private bool stopping;
        private bool disposed;

        public AsyncTextFileWriter(string name, Action<string> onError)
        {
            this.onError = onError;
            worker = new Thread(Loop);
            worker.IsBackground = true;
            worker.Name = string.IsNullOrEmpty(name) ? "pet-async-writer" : name;
            worker.Start();
        }

        public void Append(string path, string text)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(text)) return;
            lock (gate)
            {
                if (disposed || stopping) return;
                Work w = new Work();
                w.Path = path;
                w.Text = text;
                queue.Enqueue(w);
            }
            signal.Set();
        }

        public bool Flush(int timeoutMs)
        {
            if (disposed) return true;
            if (timeoutMs <= 0) timeoutMs = 3000;
            ManualResetEvent done = new ManualResetEvent(false);
            lock (gate)
            {
                if (disposed || stopping) return true;
                Work w = new Work();
                w.Done = done;
                queue.Enqueue(w);
            }
            signal.Set();
            bool ok = done.WaitOne(timeoutMs);
            done.Close();
            return ok;
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                stopping = true;
            }
            signal.Set();
            try { if (worker != Thread.CurrentThread) worker.Join(3000); } catch { }
            try { signal.Close(); } catch { }
        }

        private void Loop()
        {
            while (true)
            {
                Work w = null;
                lock (gate)
                {
                    if (queue.Count > 0) w = queue.Dequeue();
                    else if (stopping) return;
                }
                if (w == null)
                {
                    signal.WaitOne(1000);
                    continue;
                }
                if (w.Done != null)
                {
                    w.Done.Set();
                    continue;
                }

                // 一次最多合并 256 行再落盘，避免每行 open/close 一次文件。
                StringBuilder batch = new StringBuilder();
                batch.Append(w.Text);
                string batchPath = w.Path;
                int batchCount = 1;
                lock (gate)
                {
                    while (batchCount < 256 && queue.Count > 0)
                    {
                        Work next = queue.Peek();
                        if (next.Done != null || !string.Equals(next.Path, batchPath, StringComparison.OrdinalIgnoreCase))
                            break;
                        queue.Dequeue();
                        batch.Append(next.Text);
                        batchCount++;
                    }
                }
                try
                {
                    File.AppendAllText(batchPath, batch.ToString(), new UTF8Encoding(false));
                }
                catch (Exception ex)
                {
                    if (onError != null) onError("async append fail " + ex.Message);
                }
            }
        }
    }

    // ------------------------------------------------------------ 临时文件清理

    internal sealed class TempCleanupResult
    {
        public int Files;
        public int Directories;
        public long Bytes;
        public int Total { get { return Files + Directories; } }
    }

    internal static class TempJanitor
    {
        /// <summary>只删 root 下、匹配后缀、最后写入早于 cutoff 且不是重解析点的文件/目录。</summary>
        public static TempCleanupResult Cleanup(string root, string[] filePatterns,
            string[] dirPatterns, DateTime cutoff, int maxItems)
        {
            TempCleanupResult result = new TempCleanupResult();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return result;
            if (maxItems <= 0) maxItems = 200;
            string fullRoot;
            try { fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar); }
            catch { return result; }

            if (filePatterns != null)
            {
                for (int p = 0; p < filePatterns.Length && result.Total < maxItems; p++)
                {
                    string[] files;
                    try { files = Directory.GetFiles(fullRoot, filePatterns[p], SearchOption.TopDirectoryOnly); }
                    catch { continue; }
                    for (int i = 0; i < files.Length && result.Total < maxItems; i++)
                    {
                        string path = files[i];
                        if (!IsSafeChild(fullRoot, path)) continue;
                        try
                        {
                            FileInfo fi = new FileInfo(path);
                            if (!fi.Exists || fi.LastWriteTime > cutoff) continue;
                            if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                            long len = fi.Length;
                            File.Delete(path);
                            result.Files++;
                            result.Bytes += len;
                        }
                        catch { }
                    }
                }
            }

            if (dirPatterns != null)
            {
                for (int p = 0; p < dirPatterns.Length && result.Total < maxItems; p++)
                {
                    string[] dirs;
                    try { dirs = Directory.GetDirectories(fullRoot, dirPatterns[p], SearchOption.TopDirectoryOnly); }
                    catch { continue; }
                    for (int i = 0; i < dirs.Length && result.Total < maxItems; i++)
                    {
                        string path = dirs[i];
                        if (!IsSafeChild(fullRoot, path)) continue;
                        try
                        {
                            DirectoryInfo di = new DirectoryInfo(path);
                            if (!di.Exists || di.LastWriteTime > cutoff) continue;
                            if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                            long len = DirectoryBytes(di);
                            Directory.Delete(path, true);
                            result.Directories++;
                            result.Bytes += len;
                        }
                        catch { }
                    }
                }
            }
            return result;
        }

        private static bool IsSafeChild(string root, string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(full, root, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static long DirectoryBytes(DirectoryInfo dir)
        {
            long sum = 0;
            try
            {
                foreach (FileInfo f in dir.GetFiles("*", SearchOption.AllDirectories))
                {
                    try { sum += f.Length; } catch { }
                }
            }
            catch { }
            return sum;
        }
    }
}
