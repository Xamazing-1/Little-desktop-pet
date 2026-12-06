// 小小桌宠 · 问答学习
// 她把“没懂、想追问”的问题记在 profile 里；用户下一句正面回答后，
// 压成一条长期记忆，同时追加到 data\learned_qa.md，方便以后翻看。

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private readonly object askLearnGate = new object();
        private string askLearnPath;

        private void EnsureAskLearning()
        {
            if (!string.IsNullOrEmpty(askLearnPath)) return;
            try
            {
                string root = string.IsNullOrEmpty(dataDir) ? Path.Combine(AppDir, "data") : dataDir;
                askLearnPath = Path.Combine(root, "learned_qa.md");
            }
            catch { askLearnPath = ""; }
        }

        /// <summary>她刚问出一个问题：先记下来，等下一句回答。</summary>
        private void SetPendingQuestion(string question, string topic)
        {
            string q = ChatPersona.Clean(question, 80);
            if (q.Length < 3) return;
            if (!q.EndsWith("?", StringComparison.Ordinal) && !q.EndsWith("？", StringComparison.Ordinal))
                q += "？";
            if (profile == null) return;
            profile.PendingQuestion = q;
            profile.PendingQuestionTopic = ChatPersona.Clean(topic, 80);
            profile.PendingQuestionTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            SaveProfile();
            Log("ask pending question=" + q);
        }

        /// <summary>问题没得到正面回答，或者已经学完：清掉待回答状态。</summary>
        private void ClearPendingQuestion()
        {
            if (profile == null) return;
            if (string.IsNullOrEmpty(profile.PendingQuestion)
                && string.IsNullOrEmpty(profile.PendingQuestionTopic)
                && string.IsNullOrEmpty(profile.PendingQuestionTime)) return;
            profile.PendingQuestion = "";
            profile.PendingQuestionTopic = "";
            profile.PendingQuestionTime = "";
            SaveProfile();
        }

        /// <summary>
        /// 用户下一句是刚才问题的回答：写入问答笔记和长期记忆，并返回本轮临时上下文。
        /// 回答不像答案（不知道/算了/反问）时只清状态，返回一句“别追问”的提示。
        /// </summary>
        private string AskLearningConsumeAnswer(string answer)
        {
            if (profile == null) return "";
            string q = profile.PendingQuestion ?? "";
            string topic = profile.PendingQuestionTopic ?? "";
            ClearPendingQuestion();
            if (q.Length == 0) return "";

            string clean = ChatPersona.Clean(answer, 300);
            if (!AskLogic.IsUsableAnswer(clean))
            {
                Log("ask answer skipped question=" + q);
                return "你刚才问过「" + q + "」，但对方这次没有正面回答；别再追问，换个话题。";
            }

            string fact = AskLogic.BuildFact(q, clean, ChatPersona.MaxMemoryChars);
            if (fact.Length > 0 && dataReady)
            {
                try
                {
                    string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                    List<ChatMemory> merged = ChatPersona.MergeMemories(MemorySnapshot(), new string[] { fact }, now);
                    lock (memoryGate)
                    {
                        memories.Clear();
                        memories.AddRange(merged);
                    }
                    SaveMemories();
                    EnsureLayeredMemory();
                    Log("ask learned fact=" + fact);
                }
                catch (Exception ex) { Log("ask learn memory fail " + ex.Message); }
            }
            AskLearningAppend(q, clean, topic);
            return AskLogic.BuildContext(q, clean);
        }

        /// <summary>问答学习单独留一份可读记录；不参与记忆梯度，清聊天时一起删。</summary>
        private void AskLearningAppend(string question, string answer, string topic)
        {
            EnsureAskLearning();
            if (askLearnPath.Length == 0) return;
            try
            {
                lock (askLearnGate)
                {
                    string dir = Path.GetDirectoryName(askLearnPath);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    bool exists = File.Exists(askLearnPath);
                    using (StreamWriter sw = new StreamWriter(askLearnPath, true, new UTF8Encoding(false)))
                    {
                        if (!exists)
                        {
                            sw.WriteLine("# 小小桌宠 · 问答学习");
                            sw.WriteLine();
                        }
                        string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                        sw.WriteLine("## " + now);
                        if (!string.IsNullOrEmpty(topic))
                            sw.WriteLine("- 话题：" + ChatPersona.Clean(topic, 80));
                        sw.WriteLine("- 我问：" + ChatPersona.Clean(question, 80));
                        sw.WriteLine("- 你答：" + ChatPersona.Clean(answer, 300));
                        sw.WriteLine();
                    }
                }
            }
            catch (Exception ex) { Log("ask learn note fail " + ex.Message); }
        }

        private void AskLearningClear()
        {
            ClearPendingQuestion();
            EnsureAskLearning();
            if (askLearnPath.Length == 0) return;
            try { if (File.Exists(askLearnPath)) File.Delete(askLearnPath); }
            catch (Exception ex) { Log("ask learn clear fail " + ex.Message); }
        }
    }
}
