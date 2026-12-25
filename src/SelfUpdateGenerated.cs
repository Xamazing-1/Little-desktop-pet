using System;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace XiaoxiaoZhuochong
{
    internal static class SelfUpdateGenerated
    {
        // 额外附在聊天提示词后面的规则，最多 180 字；不需要就返回空字符串
        public static string ExtraPrompt() { return ""; }
        // 用户在本地聊天输入特殊句子时直接给一句回复；平时返回空字符串
        public static string HandleCommand(string userText) { return ""; }
        // 对模型生成的回复做最后微调；不需要改就原样返回 reply
        public static string TransformReply(string userText, string reply) { return reply; }
        // 想给这句回复配一张表情包就返回名字：happy、love、shy、sad、angry、cheer、sleepy、curious、hug；不配就返回空字符串
        public static string PickSticker(string userText, string reply) { return ""; }
        // 抖音私信里想主动发一张表情包就返回名字（写法同上）；不发就返回空字符串
        public static string PickDouyinSticker(string contact, string userText, string reply) { return ""; }
    }
}
