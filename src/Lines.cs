// 小小桌宠 · 桌面宠物主程序
// 素材与动作来自 Wallpaper Engine 工程 3820189840 的图鲸鲸立绘。
// 编译：见 src\build.bat（.NET Framework 4.8 + csc，无需安装任何运行时之外的依赖）

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;
using SD = System.Drawing;

namespace XiaoxiaoZhuochong
{
    internal static class Lines
    {
        public static readonly string[] Idle = new string[]
        {
            "探头——(｡･ω･｡)ﾉ", "没什么事，就是看看你。", "刚刚有一粒灰尘飘过去。",
            "你忙，我在旁边待机。", "绝对没有偷偷打哈欠。", "今天的发呆名额，还剩一点。",
            "分你一半？", "嗯？叫我了吗？", "偷偷伸个懒腰——",
            "这会儿好安静。", "小鲸鱼浮上来换口气。", "噗噜噗噜～",
            "鼠标又从那边跑过去了。", "想说点什么来着……", "完了，被发呆吃掉了。",
            "我就坐这儿，不乱跑。", "小声打个招呼：嗨。"
        };

        public static readonly string[] Poke = new string[]
        {
            "欸？", "干嘛呀 (・ω・)", "在这儿呢。", "戳到呆毛了。", "唔，痒痒的。"
        };

        public static readonly string[] Pet = new string[]
        {
            "唔……再摸一下 (〃ω〃)", "脑袋再借你的手心靠一小会儿。", "被温柔对待。",
            "呆毛也跟着软下来了。", "这样就很好了。"
        };

        public static readonly string[] Pinch1 = new string[]
        {
            "哼，小鲸鱼也会生气的 (｡•ˇ‸ˇ•｡)", "先摆一下小尾巴。", "被你捏扁一点点啦。", "我要鼓回来。"
        };

        public static readonly string[] Pinch2 = new string[]
        {
            "怎么又捏嘛……( •̀ - •́ )", "眉毛皱起来了，眼睛也有点湿。", "喂——不许偷捏。", "我可是会记住的哦。"
        };

        public static readonly string[] Pinch3 = new string[]
        {
            "再捏就、就真的哭了哦……(｡•́︿•̀｡)", "眼泪挂在眼角，正在努力忍住。", "脸颊酸酸的……", "换成摸摸头好不好。"
        };

        public static readonly string[] Cry = new string[]
        {
            "呜哇，小鲸鱼要被捏扁啦！(＞﹏＜)", "哼……鼻子酸酸的 (｡•́︿•̀｡)", "先不捏了，要轻轻摸摸头。"
        };

        public static readonly string[] Soothe = new string[]
        {
            "呜……轻轻摸就好 (｡•́︿•̀｡)", "吸吸鼻子，已经好一点点了。"
        };

        public static readonly string[] AskHug = new string[]
        {
            "手伸好啦，抱一下嘛 (つ´ω`)つ", "抱抱就原谅你。"
        };

        public static readonly string[] HugDone = new string[]
        {
            "抱到了，不许松手哦。", "嗯……这样就不难过了。", "呆毛也开心地翘起来了。"
        };

        public static readonly string[] Feed = new string[]
        {
            "端好饭碗～", "饭来啦！(๑´ڡ`๑)", "小口啊呜，不许饭粒逃走。"
        };

        public static readonly string[] FeedDone = new string[]
        {
            "吃饱啦，谢谢你。", "碗见底了，满足。", "再来一点点也可以……开玩笑的。"
        };

        public static readonly string[] Hungry = new string[]
        {
            "肚子有点空了……想吃大白饭。", "饭碗在哪儿呀？", "闻到饭的味道了吗？"
        };

        public static readonly string[] Study = new string[]
        {
            "再看一页……就一页！", "先记下来，免得它跑掉。", "嘘，我在和这道题对视。",
            "这段有点绕……我把它拆成小块吃掉，啊不是，读掉。", "先别告诉我答案。", "翻页，沙啦——",
            "这几个字怎么越看越陌生……眨眨眼，再认一次。"
        };

        public static readonly string[] StudyDone = new string[]
        {
            "学完这一轮啦，抬头等你摸摸头。", "这一轮看完了。摸摸头，就再来一轮。"
        };

        // 很久没人理的时候小声嘀咕
        public static readonly string[] Neglect = new string[]
        {
            "主人已经忘了我了吗？", "陪陪我好吗？", "鱼鱼一个人好孤单"
        };

        public static readonly string[] NoFeed = new string[]
        {
            "先安抚我一下，再吃饭好不好。", "现在不想吃，先摸摸头嘛。"
        };

        public static string Pick(Random r, string[] pool)
        {
            return pool[r.Next(pool.Length)];
        }
    }
}
