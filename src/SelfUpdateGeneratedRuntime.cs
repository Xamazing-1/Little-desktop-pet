// 小小桌宠 · 自更新生成代码的安全调用层
// 生成的方法只做纯文本处理；这里统一 try/catch 和长度限制，出错就退回原样，不影响正常聊天。

using System;

namespace XiaoxiaoZhuochong
{
    internal static class SelfUpdateGeneratedRuntime
    {
        public static string ExtraPrompt()
        {
            try
            {
                string s = SelfUpdateGenerated.ExtraPrompt();
                s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                if (s.Length > 240) s = s.Substring(0, 240).Trim();
                return s;
            }
            catch { return ""; }
        }

        public static string HandleCommand(string userText)
        {
            try
            {
                string s = SelfUpdateGenerated.HandleCommand(userText ?? "");
                s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                if (s.Length == 0) return "";
                if (s.Length > 80) s = s.Substring(0, 80).Trim();
                return s;
            }
            catch { return ""; }
        }

        public static string TransformReply(string userText, string reply)
        {
            string original = reply ?? "";
            try
            {
                string s = SelfUpdateGenerated.TransformReply(userText ?? "", original);
                if (string.IsNullOrEmpty(s)) return original;
                s = s.Replace("\r", " ").Replace("\n", " ").Trim();
                if (s.Length == 0 || s.Length > 160) return original;
                return s;
            }
            catch { return original; }
        }

        public static string PickSticker(string userText, string reply)
        {
            try
            {
                string s = StickerLogic.NormalizeName(SelfUpdateGenerated.PickSticker(userText ?? "", reply ?? ""));
                return s.Length > 0 && StickerLogic.IsValid(s) ? s : "";
            }
            catch { return ""; }
        }

        public static string PickDouyinSticker(string contact, string userText, string reply)
        {
            try
            {
                string s = StickerLogic.NormalizeName(SelfUpdateGenerated.PickDouyinSticker(contact ?? "", userText ?? "", reply ?? ""));
                return s.Length > 0 && StickerLogic.IsValid(s) ? s : "";
            }
            catch { return ""; }
        }
    }
}