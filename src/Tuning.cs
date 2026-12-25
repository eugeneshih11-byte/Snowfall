using System;
using System.Collections.Generic;
using System.IO;

// The same schema drives validation, live controls, defaults and file storage.
sealed class Tuning
{
    internal sealed class Option
    {
        public readonly string key;
        readonly string rawTitle,
            rawUnit,
            rawHint;
        public string title => UiLanguage.Text(rawTitle);
        public string unit => UiLanguage.Text(rawUnit);
        public string hint => UiLanguage.Text(rawHint);
        public readonly int page,
            min,
            max,
            step,
            initial;
        public bool Toggle
        {
            get { return unit == "switch"; }
        }

        public Option(
            int page,
            string key,
            string title,
            string hint,
            int min,
            int max,
            int step,
            int initial,
            string unit
        )
        {
            this.key = key;
            rawTitle = title;
            this.page = page;
            rawHint = hint;
            this.min = min;
            this.max = max;
            this.step = step;
            this.initial = initial;
            rawUnit = unit;
        }

        public int Clamp(int n)
        {
            double t = (Math.Max(min, Math.Min(max, n)) - min) / (double)step;
            return Math.Min(max, min + (int)Math.Round(t, MidpointRounding.AwayFromZero) * step);
        }
    }

    public static readonly Option[] Options =
    {
        new Option(0, "flakes", "飄雪數量", "畫面中一般雪花的數量", 0, 240, 2, 84, " 顆"),
        new Option(0, "fall", "飄落速度", "調整一般雪花的下落速度", 20, 250, 5, 100, "%"),
        new Option(0, "size", "雪花大小", "只調整雪花的外觀", 40, 240, 5, 100, "%"),
        new Option(0, "settle", "積雪速度", "設為 0% 可只看飄雪", 0, 300, 5, 100, "%"),
        new Option(0, "height", "積雪上限", "調整一般視窗與桌面可堆積的高度", 8, 120, 2, 64, " px"),
        new Option(
            0,
            "preview",
            "工作列預覽積雪",
            "偵測滑鼠停留時出現的預覽視窗",
            0,
            1,
            1,
            1,
            "switch"
        ),
        new Option(
            1,
            "storm",
            "暴風雪",
            "關閉會立即停風，自動輪替時也會跳過暴風雪",
            0,
            1,
            1,
            1,
            "switch"
        ),
        new Option(
            1,
            "auto",
            "自動輪替天氣",
            "只輪替已開啟的天氣，關閉後可用下方按鈕手動切換",
            0,
            1,
            1,
            1,
            "switch"
        ),
        new Option(1, "stormTime", "暴風雪時長", "控制每一場暴風雪的持續時間", 5, 60, 1, 14, " 秒"),
        new Option(1, "calm", "一般飄雪時長", "每一輪天氣開始前的飄雪時間", 1, 90, 1, 5, " 秒"),
        new Option(1, "wind", "陣風速度", "調整風帶裡斜飛的雪粉，不加快積雪", 20, 250, 5, 100, "%"),
        new Option(
            1,
            "powder",
            "飛雪密度",
            "調整風帶內的視覺密度，不加快積雪",
            10,
            220,
            5,
            100,
            "%"
        ),
        new Option(1, "width", "風帶寬度", "調整暴風雪影響的範圍", 35, 240, 5, 100, "%"),
        new Option(1, "strong", "強烈暴風雪", "同時增強風勢與局部降雪量", 0, 1, 1, 0, "switch"),
        new Option(2, "sun", "太陽", "關閉後停止日照與加熱", 0, 1, 1, 1, "switch"),
        new Option(2, "water", "融水", "關閉後清除積水，雪仍會消融", 0, 1, 1, 1, "switch"),
        new Option(2, "rise", "日出位置", "從螢幕左緣算起，調高可向右移", 2, 98, 1, 8, "%"),
        new Option(2, "set", "日落位置", "小於日出位置時，太陽由右向左走", 2, 98, 1, 92, "%"),
        new Option(2, "noon", "正午高度", "從螢幕底部往上量的最高點", 35, 96, 1, 91, "%"),
        new Option(2, "day", "晴天時長", "從日出到日落的時間", 6, 90, 1, 21, " 秒"),
        new Option(2, "thaw", "融雪速度", "調整日照下雪堆與雪球消融的速度", 15, 300, 5, 100, "%"),
        new Option(2, "heat", "靠近太陽加熱", "拿起雪球靠近太陽時的額外熱度", 0, 300, 5, 100, "%"),
        new Option(2, "drops", "水滴大小", "調整融水聚成水滴的大小", 50, 180, 5, 100, "%"),
        new Option(
            2,
            "flow",
            "排水速度",
            "積水沿雪面流動，從兩側底角排出",
            70,
            650,
            10,
            260,
            " px/s"
        ),
        new Option(2, "depth", "水面高度上限", "僅二維模式限制底部可見的水深", 4, 40, 1, 18, " px"),
        new Option(2, "alpha", "融水不透明度", "降低水滴與水流對畫面的遮擋", 0, 100, 5, 85, "%"),
        new Option(
            3,
            "shakeWindow",
            "搖動視窗甩雪",
            "抓住標題列快速左右搖，換向越快，積雪和雪球飛得越遠",
            0,
            1,
            1,
            1,
            "switch"
        ),
        new Option(
            3,
            "motion",
            "傾斜控制",
            "使用加速度計感應傾斜與晃動，也能手動控制",
            0,
            1,
            1,
            0,
            "switch"
        ),
        new Option(
            3,
            "sensitivity",
            "傾斜靈敏度",
            "控制感測反應與「搖一下」的力度",
            40,
            200,
            5,
            100,
            "%"
        ),
        new Option(3, "pickup", "左鍵撿起雪球", "按住拖曳，放開就能丟出", 0, 1, 1, 1, "switch"),
        new Option(3, "gravity", "重力", "調整雪球、碎雪和水滴的下落加速度", 30, 230, 5, 100, "%"),
        new Option(3, "friction", "滾動阻力", "數值越高，雪球越快停下來", 20, 260, 5, 100, "%"),
        new Option(
            3,
            "strength",
            "碎裂門檻",
            "調整落地、撞牆和雪球互撞的碎裂難度",
            30,
            220,
            5,
            100,
            "%"
        ),
        new Option(
            3,
            "maxRadius",
            "滾球半徑上限",
            "控制直接滾雪時能長到多大",
            12,
            72,
            1,
            43,
            " px"
        ),
        new Option(3, "throw", "拋擲力道", "調整放開滑鼠時的初速度", 25, 180, 5, 100, "%"),
        new Option(3, "merge", "大小雪球融合", "大球緩慢碰到小球時吸收小球", 0, 1, 1, 1, "switch"),
        new Option(
            4,
            "volume",
            "3D 模擬",
            "關閉會回到 2D 並關閉試驗場，兩種模式的積雪分開計算",
            0,
            1,
            1,
            0,
            "switch"
        ),
        new Option(
            4,
            "smooth3",
            "流暢優先",
            "使用 7 px 雪粒、36 px 桌面景深和 2 次求解。關閉恢復下方設定。切換會重新積雪",
            0,
            1,
            1,
            1,
            "switch"
        ),
        new Option(
            4,
            "spacing",
            "雪粒間距",
            "間距越小，粒子越細。改動會重建場景",
            3,
            7,
            1,
            5,
            " px"
        ),
        new Option(4, "tank", "桌面景深", "前後方向的空間。改動會重建場景", 36, 108, 6, 54, " px"),
        new Option(4, "loops", "求解次數", "每次物理更新中校正水壓與接觸的次數", 2, 8, 1, 3, " 次"),
        new Option(4, "stick", "雪粒黏結力", "增強相鄰雪粒結團的傾向", 0, 240, 5, 100, "%"),
        new Option(
            4,
            "viscosity",
            "水的黏滯度",
            "調高會減弱粒子之間的相對運動",
            10,
            250,
            5,
            100,
            "%"
        ),
        new Option(8, "english", "語言", "English", 0, 1, 1, 0, "switch"),
        new Option(7, "seat", "螢幕位置", "自動、左邊或右邊", 0, 2, 1, 0, ""),
    };
    readonly Dictionary<string, int> values = new Dictionary<string, int>();
    public int this[string key]
    {
        get { return values[key]; }
    }

    public double Scale(string key)
    {
        return values[key] * .01;
    }

    public bool Is(string key)
    {
        return values[key] != 0;
    }

    public Tuning()
    {
        Reset(-1);
    }

    public void Reset(int group)
    {
        foreach (var p in Options)
            if (group < 0 || p.page == group)
                values[p.key] = p.initial;
    }

    public void Set(string key, int n)
    {
        foreach (var p in Options)
            if (p.key == key)
            {
                values[key] = p.Clamp(n);
                return;
            }
    }

    public static string Location
    {
        get
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Snowfall",
                "settings.ini"
            );
        }
    }

    public static Tuning Read(string path)
    {
        var t = new Tuning();
        try
        {
            if (File.Exists(path))
                foreach (string line in File.ReadAllLines(path))
                {
                    var item = line.Split('=');
                    int n;
                    if (item.Length == 2 && Int32.TryParse(item[1], out n))
                        t.Set(item[0].Trim(), n);
                }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return t;
    }

    public bool Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            using (var output = new StreamWriter(temp, false, System.Text.Encoding.UTF8))
            {
                foreach (var p in Options)
                    output.WriteLine(p.key + "=" + values[p.key]);
            }
            if (File.Exists(path))
                File.Replace(temp, path, null);
            else
                File.Move(temp, path);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
