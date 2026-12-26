// 小小桌宠 · 节日识别与祝福文案（不碰 WPF / WebView2，可单测）
// 支持公历节日、农历传统节日、清明、母亲节、父亲节；同一天只发一句，按白名单联系人记录发送状态。

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal sealed class HolidayInfo
    {
        public string Id;
        public string Name;
        public string[] Messages;
    }

    internal static class HolidayLogic
    {
        // 只在白天发，避免半夜打扰。
        public const int SendStartHour = 8;
        public const int SendEndHour = 23;
        public const int KeepDays = 45;

        private static readonly HolidayInfo NewYear = Make("newyear", "元旦", new string[]
        {
            "元旦快乐！新的一年也要开开心心的，我还在老地方陪着你呀～",
            "元旦快乐呀，今天记得给自己放个小假，别太累啦。"
        });

        private static readonly HolidayInfo Valentine = Make("valentine", "情人节", new string[]
        {
            "情人节快乐呀！今天也要开开心心的～",
            "情人节快乐，愿你一直被认真对待、被好好喜欢着。"
        });

        private static readonly HolidayInfo LaborDay = Make("labor", "劳动节", new string[]
        {
            "劳动节快乐！难得放假，好好歇一歇吧～",
            "五一快乐呀，忙了这么久，今天记得给自己留点休息时间。"
        });

        private static readonly HolidayInfo ChildrensDay = Make("children", "儿童节", new string[]
        {
            "儿童节快乐！不管多大，今天都可以理直气壮地要颗糖吃～",
            "六一快乐呀，愿你一直留一点小孩子的心气。"
        });

        private static readonly HolidayInfo TeachersDay = Make("teachers", "教师节", new string[]
        {
            "教师节快乐！今天记得跟老师问声好呀～",
            "教师节快乐，愿每一位老师都顺心健康。"
        });

        private static readonly HolidayInfo NationalDay = Make("national", "国庆节", new string[]
        {
            "国庆节快乐！难得的长假，好好玩、好好休息～",
            "十一快乐呀，出门注意安全，玩得开心。"
        });

        private static readonly HolidayInfo Christmas = Make("christmas", "圣诞节", new string[]
        {
            "圣诞快乐！今天也要开开心心的，记得许个愿～",
            "圣诞快乐呀～希望今天有人给你准备一点小惊喜。"
        });

        private static readonly HolidayInfo Qingming = Make("qingming", "清明节", new string[]
        {
            "清明安康，今天记得早点休息，路上注意安全。",
            "清明安康，愿你和家人都平平安安。"
        });

        private static readonly HolidayInfo MothersDay = Make("mothers", "母亲节", new string[]
        {
            "母亲节快乐！今天记得跟妈妈说句暖心的话呀～",
            "母亲节快乐，愿妈妈身体健康、天天顺心。"
        });

        private static readonly HolidayInfo FathersDay = Make("fathers", "父亲节", new string[]
        {
            "父亲节快乐！今天也跟爸爸说句话吧，他嘴上不说，心里会高兴的～",
            "父亲节快乐，愿爸爸身体健康、事事顺心。"
        });

        private static readonly HolidayInfo NewYearsEve = Make("chuxi", "除夕", new string[]
        {
            "除夕快乐！今晚记得吃顿好的，好好陪陪家里人，我在这儿给你守岁～",
            "除夕啦，新的一年快到了，愿你顺顺利利、平平安安。"
        });

        private static readonly HolidayInfo SpringFestival = Make("spring", "春节", new string[]
        {
            "春节快乐！新的一年也要好好的，吃好喝好，别把自己忙坏啦。",
            "过年啦！新年快乐，愿你今年想做的事都能做成～",
            "新春快乐呀！新的一岁，我们一起慢慢往前走。"
        });

        private static readonly HolidayInfo LanternFestival = Make("lantern", "元宵节", new string[]
        {
            "元宵节快乐！记得吃碗热乎的汤圆，甜甜蜜蜜的～",
            "元宵节快乐呀，今晚记得看看灯、吃口汤圆。"
        });

        private static readonly HolidayInfo DragonBoat = Make("dragonboat", "端午节", new string[]
        {
            "端午安康！记得吃粽子，甜口咸口都要好好吃饭～",
            "端午安康，愿你顺顺利利、平平安安。"
        });

        private static readonly HolidayInfo Qixi = Make("qixi", "七夕", new string[]
        {
            "七夕快乐呀！今天也要甜甜蜜蜜的～",
            "七夕快乐，愿你喜欢的人也同样喜欢你。"
        });

        private static readonly HolidayInfo MidAutumn = Make("midautumn", "中秋节", new string[]
        {
            "中秋节快乐！今晚记得赏赏月、吃块月饼，我给你留着祝福呢～",
            "中秋快乐呀，月圆人团圆，愿你身边的人都平平安安。"
        });

        private static readonly HolidayInfo Chongyang = Make("chongyang", "重阳节", new string[]
        {
            "重阳节安康！记得给家里的长辈打个电话呀～",
            "重阳安康，愿家里的长辈都健康长寿。"
        });

        private static readonly HolidayInfo Laba = Make("laba", "腊八节", new string[]
        {
            "腊八节快乐！记得喝碗热乎的腊八粥～",
            "腊八安康，天冷记得添衣，别冻着自己。"
        });

        private static HolidayInfo Make(string id, string name, string[] messages)
        {
            HolidayInfo h = new HolidayInfo();
            h.Id = id;
            h.Name = name;
            h.Messages = messages;
            return h;
        }

        public static bool InSendWindow(DateTime now)
        {
            return now.Hour >= SendStartHour && now.Hour < SendEndHour;
        }

        /// <summary>返回当天所有节日，先公历后农历；同一天重合时调用方取第一个即可。</summary>
        public static List<HolidayInfo> GetHolidays(DateTime date)
        {
            List<HolidayInfo> list = new List<HolidayInfo>();
            DateTime d = date.Date;
            AddSolar(list, d);
            AddLunar(list, d);
            return list;
        }

        public static HolidayInfo GetHoliday(DateTime date)
        {
            List<HolidayInfo> list = GetHolidays(date);
            return list.Count > 0 ? list[0] : null;
        }

        private static void AddSolar(List<HolidayInfo> list, DateTime d)
        {
            int m = d.Month, day = d.Day;
            if (m == 1 && day == 1) Add(list, NewYear);
            else if (m == 2 && day == 14) Add(list, Valentine);
            else if (m == 5 && day == 1) Add(list, LaborDay);
            else if (m == 6 && day == 1) Add(list, ChildrensDay);
            else if (m == 9 && day == 10) Add(list, TeachersDay);
            else if (m == 10 && day == 1) Add(list, NationalDay);
            else if (m == 12 && day == 25) Add(list, Christmas);
            if (m == 4 && day == QingmingDay(d.Year)) Add(list, Qingming);
            if (m == 5 && d.DayOfWeek == DayOfWeek.Sunday && day >= 8 && day <= 14) Add(list, MothersDay);
            if (m == 6 && d.DayOfWeek == DayOfWeek.Sunday && day >= 15 && day <= 21) Add(list, FathersDay);
        }

        // 21 世纪清明日期：4 月 4~6 日。
        internal static int QingmingDay(int year)
        {
            int y = year % 100;
            int day = (int)Math.Floor(y * 0.2422 + 4.81) - y / 4;
            if (day < 1) day = 1;
            if (day > 30) day = 30;
            return day;
        }

        private static void AddLunar(List<HolidayInfo> list, DateTime d)
        {
            try
            {
                ChineseLunisolarCalendar cal = new ChineseLunisolarCalendar();
                if (d < cal.MinSupportedDateTime || d > cal.MaxSupportedDateTime) return;
                int lunarYear = cal.GetYear(d);
                int rawMonth = cal.GetMonth(d);
                int day = cal.GetDayOfMonth(d);
                int leapMonth = cal.GetLeapMonth(lunarYear);
                bool isLeapMonth = leapMonth > 0 && rawMonth == leapMonth;
                int month = rawMonth;
                if (leapMonth > 0 && rawMonth >= leapMonth) month--;
                if (isLeapMonth) return;  // 闰月不过传统节日

                if (month == 12 && day == cal.GetDaysInMonth(lunarYear, rawMonth))
                {
                    Add(list, NewYearsEve);
                    return;
                }
                if (month == 1 && day == 1) Add(list, SpringFestival);
                else if (month == 1 && day == 15) Add(list, LanternFestival);
                else if (month == 5 && day == 5) Add(list, DragonBoat);
                else if (month == 7 && day == 7) Add(list, Qixi);
                else if (month == 8 && day == 15) Add(list, MidAutumn);
                else if (month == 9 && day == 9) Add(list, Chongyang);
                else if (month == 12 && day == 8) Add(list, Laba);
            }
            catch { }
        }

        private static void Add(List<HolidayInfo> list, HolidayInfo h)
        {
            if (h == null || list.Contains(h)) return;
            list.Add(h);
        }

        public static string BuildGreeting(HolidayInfo holiday, int variant)
        {
            if (holiday == null || holiday.Messages == null || holiday.Messages.Length == 0) return "";
            int len = holiday.Messages.Length;
            int index = variant % len;
            if (index < 0) index += len;
            return holiday.Messages[index] ?? "";
        }

        public static string BuildSentKey(DateTime date, string holidayId, string contact)
        {
            string name = (contact ?? "").Trim();
            return date.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "|" + (holidayId ?? "") + "|" + name;
        }

        public static HashSet<string> LoadSent(string path, DateTime now)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return set;
            try
            {
                DateTime today = now.Date;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = (lines[i] ?? "").Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    if (!KeepKey(line, today)) continue;
                    set.Add(line);
                }
            }
            catch { }
            return set;
        }

        public static void SaveSent(string path, IEnumerable<string> keys)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                List<string> list = new List<string>();
                if (keys != null)
                {
                    foreach (string k in keys)
                    {
                        string s = (k ?? "").Trim();
                        if (s.Length > 0 && !list.Contains(s)) list.Add(s);
                    }
                }
                list.Sort(StringComparer.Ordinal);
                File.WriteAllLines(path, list.ToArray(), new UTF8Encoding(false));
            }
            catch { }
        }

        internal static bool KeepKey(string key, DateTime today)
        {
            if (string.IsNullOrEmpty(key) || key.Length < 9) return false;
            DateTime dt;
            if (!DateTime.TryParseExact(key.Substring(0, 8), "yyyyMMdd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) return false;
            dt = dt.Date;
            return dt >= today.AddDays(-KeepDays) && dt <= today.AddDays(5);
        }
    }
}