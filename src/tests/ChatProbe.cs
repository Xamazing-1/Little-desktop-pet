// 对话链路联调小工具：用和桌宠完全相同的请求体打一遍 llama-server，把每个 SSE 增量打出来
using System;
using System.IO;
using System.Net;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal static class ChatProbe
    {
        private static int Main(string[] args)
        {
            string user = args.Length > 0 ? args[0] : "你好呀，你是谁？";
            string json = ChatLogic.BuildRequestJson("local", ChatLogic.SystemPrompt(2, 194.0),
                new ChatTurn[0], user, 320);
            Console.WriteLine("REQ " + json);
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:18099/v1/chat/completions");
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Proxy = null;
            req.Timeout = 20000;
            req.ReadWriteTimeout = 120000;
            byte[] body = Encoding.UTF8.GetBytes(json);
            req.ContentLength = body.Length;
            using (Stream rs = req.GetRequestStream()) rs.Write(body, 0, body.Length);
            StringBuilder full = new StringBuilder();
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (ChatLogic.IsDone(line)) break;
                    string piece = ChatLogic.SseContent(line);
                    if (piece.Length == 0) continue;
                    full.Append(piece);
                    Console.WriteLine("DELTA [" + piece.Replace("\n", "\\n") + "]");
                }
            }
            Console.WriteLine("RAW [" + full.ToString().Replace("\n", "\\n") + "]");
            Console.WriteLine("CLEAN [" + ChatLogic.StripThink(full.ToString()).Replace("\n", "\\n") + "]");
            return 0;
        }
    }
}
