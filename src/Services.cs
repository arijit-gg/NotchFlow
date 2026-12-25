using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace NotchFlow
{
    public class AppConfig
    {
        public string Theme { get; set; }
        public string IslandMode { get; set; } // "Notch" or "Island"
        public bool AutoHideFullscreen { get; set; }
        public bool GameStripFullscreen { get; set; }
        public bool StartWithWindows { get; set; }
        public bool ShowClockIdle { get; set; }
        public bool ShowLyrics { get; set; }
        public string WeatherCity { get; set; }
        public double WeatherLat { get; set; }
        public double WeatherLon { get; set; }
        public int CollapsedWidth { get; set; }
        public int CollapsedHeight { get; set; }
        public double GlassClarity { get; set; }     // 0.0 (frosted) -> 1.0 (crystal clear)
        public double GlassBlur { get; set; }        // 4 -> 32 blur radius
        public bool GlassRefraction { get; set; }    // subtle optical lens zoom & caustic rim
        public bool MacDockEnabled { get; set; }         // macOS Liquid Glass dock replacing Windows taskbar
        public double DockIconSize { get; set; }         // 28 -> 68 px
        public double DockIconGap { get; set; }          // 2 -> 16 px
        public double DockMagnification { get; set; }    // 0.0 -> 0.90 zoom bonus
        public double DockBottomMargin { get; set; }     // 0 -> 32 px
        public bool DockAutoHideFullscreen { get; set; } // hide dock in fullscreen apps
        public bool DockShowTooltips { get; set; }       // hover app name bubbles
        public bool DockLaunchBounce { get; set; }       // bounce animation when launching apps
        public bool LiveWallpaperEnabled { get; set; }
        public string LiveWallpaperPath { get; set; }
        public bool LiveWallpaperMuted { get; set; }
        public double LiveWallpaperVolume { get; set; }
        public bool LiveWallpaperPauseFullscreen { get; set; }
        public bool GameDrawerEnabled { get; set; }
        public string GameDrawerSide { get; set; } // "Right" or "Left"
        public bool GameDrawerEdgeTrigger { get; set; }
        public bool GameDrawerHoverOpen { get; set; }
        public bool GameDrawerAutoHideOnLaunch { get; set; }
        public bool GameDrawerAnimations { get; set; }
        public bool GameDrawerShowStats { get; set; }
        public double GameDrawerCardSize { get; set; }
        public int GameDrawerColumns { get; set; }
        public double GameDrawerOpacity { get; set; }
        public List<GameItem> Games { get; set; }
        public string ScratchpadText { get; set; }
        public List<PinnedShortcut> Shortcuts { get; set; }
        public List<ReminderItem> Reminders { get; set; }
        public List<ShelfFileItem> ShelfFiles { get; set; }
        public List<ClipboardItem> PinnedClips { get; set; }

        public AppConfig()
        {
            Theme = "Liquid Glass";
            IslandMode = "Notch";
            AutoHideFullscreen = true;
            GameStripFullscreen = true;
            StartWithWindows = false;
            ShowClockIdle = true;
            ShowLyrics = false;
            WeatherCity = "New Delhi";
            WeatherLat = 28.6139;
            WeatherLon = 77.2090;
            CollapsedWidth = 220;
            CollapsedHeight = 34;
            GlassClarity = 0.72;
            GlassBlur = 14;
            GlassRefraction = true;
            MacDockEnabled = true;
            DockIconSize = 44;
            DockIconGap = 6;
            DockMagnification = 0.56;
            DockBottomMargin = 10;
            DockAutoHideFullscreen = true;
            DockShowTooltips = true;
            DockLaunchBounce = true;
            LiveWallpaperEnabled = false;
            LiveWallpaperPath = "";
            LiveWallpaperMuted = true;
            LiveWallpaperVolume = 0.35;
            LiveWallpaperPauseFullscreen = true;
            GameDrawerEnabled = true;
            GameDrawerSide = "Right";
            GameDrawerEdgeTrigger = true;
            GameDrawerHoverOpen = false;
            GameDrawerAutoHideOnLaunch = true;
            GameDrawerAnimations = true;
            GameDrawerShowStats = true;
            GameDrawerCardSize = 104;
            GameDrawerColumns = 3;
            GameDrawerOpacity = 0.88;
            Games = new List<GameItem>();
            ScratchpadText = "";
            Shortcuts = new List<PinnedShortcut>
            {
                new PinnedShortcut { Label = "YouTube", Target = "https://youtube.com", Glyph = "▶" },
                new PinnedShortcut { Label = "GitHub", Target = "https://github.com", Glyph = "◈" },
                new PinnedShortcut { Label = "Downloads", Target = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads", Glyph = "↓" },
                new PinnedShortcut { Label = "Explorer", Target = "explorer.exe", Glyph = "▣" }
            };
            Reminders = new List<ReminderItem>();
            ShelfFiles = new List<ShelfFileItem>();
            PinnedClips = new List<ClipboardItem>();
        }
    }

    public class GameItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Target { get; set; }
        public string IconPath { get; set; }
        public string Category { get; set; } // "Steam", "Epic", "Installed", "Custom"
        public bool Favorite { get; set; }
        public string LastPlayedIso { get; set; }
        public int PlayCount { get; set; }
        public string AccentHex { get; set; }
    }

    public class PinnedShortcut
    {
        public string Label { get; set; }
        public string Target { get; set; }
        public string Glyph { get; set; }
    }

    public class ReminderItem
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string DueIso { get; set; }
        public bool Done { get; set; }
        public bool Alerted { get; set; }

        public DateTime DueTime
        {
            get
            {
                DateTime dt;
                if (DateTime.TryParse(DueIso, out dt)) return dt;
                return DateTime.Now.AddMinutes(15);
            }
        }
    }

    public class ShelfFileItem
    {
        public string Id { get; set; }
        public string FullPath { get; set; }
        public string Name { get; set; }
        public long SizeBytes { get; set; }
        public string AddedIso { get; set; }

        public string SizeText
        {
            get
            {
                if (SizeBytes < 1024) return SizeBytes + " B";
                if (SizeBytes < 1024 * 1024) return (SizeBytes / 1024.0).ToString("0.0") + " KB";
                if (SizeBytes < 1024L * 1024L * 1024L) return (SizeBytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
                return (SizeBytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.00") + " GB";
            }
        }
    }

    public class ClipboardItem
    {
        public string Id { get; set; }
        public string Kind { get; set; } // "Text", "Link", "Image", "File"
        public string Text { get; set; }
        public string PreviewPath { get; set; }
        public string TimestampIso { get; set; }
        public bool Pinned { get; set; }
    }

    public static class ConfigStore
    {
        public static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NotchFlow");
        public static readonly string ClipImgDir = Path.Combine(DataDir, "clip_images");
        private static readonly string ConfigPath = Path.Combine(DataDir, "config.json");
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

        public static AppConfig Load()
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                Directory.CreateDirectory(ClipImgDir);
                if (File.Exists(ConfigPath))
                {
                    string raw = File.ReadAllText(ConfigPath, Encoding.UTF8);
                    AppConfig cfg = Json.Deserialize<AppConfig>(raw);
                    if (cfg != null)
                    {
                        if (cfg.Shortcuts == null) cfg.Shortcuts = new List<PinnedShortcut>();
                        if (cfg.Reminders == null) cfg.Reminders = new List<ReminderItem>();
                        if (cfg.ShelfFiles == null) cfg.ShelfFiles = new List<ShelfFileItem>();
                        if (cfg.PinnedClips == null) cfg.PinnedClips = new List<ClipboardItem>();
                        if (cfg.Games == null) cfg.Games = new List<GameItem>();
                        if (raw.IndexOf("GameDrawerEnabled") < 0) cfg.GameDrawerEnabled = true;
                        if (string.IsNullOrEmpty(cfg.GameDrawerSide)) cfg.GameDrawerSide = "Right";
                        if (raw.IndexOf("GameDrawerEdgeTrigger") < 0) cfg.GameDrawerEdgeTrigger = true;
                        if (raw.IndexOf("GameDrawerAutoHideOnLaunch") < 0) cfg.GameDrawerAutoHideOnLaunch = true;
                        if (raw.IndexOf("GameDrawerAnimations") < 0) cfg.GameDrawerAnimations = true;
                        if (raw.IndexOf("GameDrawerShowStats") < 0) cfg.GameDrawerShowStats = true;
                        if (raw.IndexOf("GameDrawerCardSize") < 0 || cfg.GameDrawerCardSize < 72) cfg.GameDrawerCardSize = 104;
                        if (cfg.GameDrawerCardSize > 140) cfg.GameDrawerCardSize = 140;
                        if (raw.IndexOf("GameDrawerColumns") < 0 || cfg.GameDrawerColumns < 2) cfg.GameDrawerColumns = 3;
                        if (cfg.GameDrawerColumns > 4) cfg.GameDrawerColumns = 4;
                        if (raw.IndexOf("GameDrawerOpacity") < 0 || cfg.GameDrawerOpacity < 0.45) cfg.GameDrawerOpacity = 0.88;
                        if (cfg.GameDrawerOpacity > 0.99) cfg.GameDrawerOpacity = 0.99;
                        if (cfg.CollapsedWidth < 160) cfg.CollapsedWidth = 220;
                        if (cfg.CollapsedHeight < 28) cfg.CollapsedHeight = 34;
                        if (cfg.GlassBlur < 4) cfg.GlassBlur = 14;
                        if (cfg.GlassBlur > 36) cfg.GlassBlur = 36;
                        if (cfg.GlassClarity <= 0 && raw.IndexOf("GlassClarity") < 0) cfg.GlassClarity = 0.72;
                        if (raw.IndexOf("GlassRefraction") < 0) cfg.GlassRefraction = true;
                        if (raw.IndexOf("MacDockEnabled") < 0) cfg.MacDockEnabled = true;
                        if (raw.IndexOf("DockIconSize") < 0 || cfg.DockIconSize < 24) cfg.DockIconSize = 44;
                        if (cfg.DockIconSize > 72) cfg.DockIconSize = 72;
                        if (raw.IndexOf("DockIconGap") < 0) cfg.DockIconGap = 6;
                        if (cfg.DockIconGap < 2) cfg.DockIconGap = 2;
                        if (cfg.DockIconGap > 18) cfg.DockIconGap = 18;
                        if (raw.IndexOf("DockMagnification") < 0) cfg.DockMagnification = 0.56;
                        if (cfg.DockMagnification < 0) cfg.DockMagnification = 0;
                        if (cfg.DockMagnification > 0.95) cfg.DockMagnification = 0.95;
                        if (raw.IndexOf("DockBottomMargin") < 0) cfg.DockBottomMargin = 10;
                        if (cfg.DockBottomMargin < 0) cfg.DockBottomMargin = 0;
                        if (cfg.DockBottomMargin > 40) cfg.DockBottomMargin = 40;
                        if (raw.IndexOf("DockAutoHideFullscreen") < 0) cfg.DockAutoHideFullscreen = true;
                        if (raw.IndexOf("DockShowTooltips") < 0) cfg.DockShowTooltips = true;
                        if (raw.IndexOf("DockLaunchBounce") < 0) cfg.DockLaunchBounce = true;
                        return cfg;
                    }
                }
            }
            catch { }
            return new AppConfig();
        }

        public static void Save(AppConfig cfg)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                string raw = Json.Serialize(cfg);
                File.WriteAllText(ConfigPath, raw, Encoding.UTF8);
            }
            catch { }
        }

        public static void SetAutoStart(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) return;
                    if (enable)
                    {
                        string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                        key.SetValue("NotchFlow", "\"" + exe + "\"");
                    }
                    else
                    {
                        key.DeleteValue("NotchFlow", false);
                    }
                }
            }
            catch { }
        }
    }

    public class ClipboardManager
    {
        public readonly List<ClipboardItem> Items = new List<ClipboardItem>();
        private readonly AppConfig _config;
        private string _lastSignature = "";
        private bool _ignoreNext;

        public ClipboardManager(AppConfig config)
        {
            _config = config;
            if (_config.PinnedClips != null)
            {
                foreach (ClipboardItem p in _config.PinnedClips)
                {
                    p.Pinned = true;
                    Items.Add(p);
                }
            }
        }

        public void IgnoreNextCopy()
        {
            _ignoreNext = true;
        }

        public bool CaptureFromClipboard()
        {
            if (_ignoreNext)
            {
                _ignoreNext = false;
                return false;
            }
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    var files = Clipboard.GetFileDropList();
                    if (files != null && files.Count > 0)
                    {
                        List<string> paths = new List<string>();
                        foreach (string f in files) paths.Add(f);
                        string joined = string.Join("\n", paths.ToArray());
                        string sig = "FILE:" + joined;
                        if (sig == _lastSignature) return false;
                        _lastSignature = sig;
                        AddItem(new ClipboardItem
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            Kind = "File",
                            Text = joined,
                            TimestampIso = DateTime.Now.ToString("o")
                        });
                        return true;
                    }
                }

                if (Clipboard.ContainsImage())
                {
                    BitmapSource img = Clipboard.GetImage();
                    if (img != null)
                    {
                        string sig = "IMG:" + img.PixelWidth + "x" + img.PixelHeight + ":" + DateTime.Now.Ticks / 10000000;
                        if (sig == _lastSignature) return false;
                        _lastSignature = sig;
                        Directory.CreateDirectory(ConfigStore.ClipImgDir);
                        string file = Path.Combine(ConfigStore.ClipImgDir, "clip_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png");
                        using (FileStream fs = new FileStream(file, FileMode.Create))
                        {
                            PngBitmapEncoder enc = new PngBitmapEncoder();
                            enc.Frames.Add(BitmapFrame.Create(img));
                            enc.Save(fs);
                        }
                        AddItem(new ClipboardItem
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            Kind = "Image",
                            Text = string.Format("Image ({0} × {1})", img.PixelWidth, img.PixelHeight),
                            PreviewPath = file,
                            TimestampIso = DateTime.Now.ToString("o")
                        });
                        return true;
                    }
                }

                if (Clipboard.ContainsText())
                {
                    string txt = Clipboard.GetText();
                    if (string.IsNullOrWhiteSpace(txt)) return false;
                    string trimmed = txt.Trim();
                    string sig = "TXT:" + trimmed;
                    if (sig == _lastSignature) return false;
                    _lastSignature = sig;
                    bool isLink = Regex.IsMatch(trimmed, @"^https?://\S+$", RegexOptions.IgnoreCase);
                    AddItem(new ClipboardItem
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Kind = isLink ? "Link" : "Text",
                        Text = trimmed.Length > 4000 ? trimmed.Substring(0, 4000) : trimmed,
                        TimestampIso = DateTime.Now.ToString("o")
                    });
                    return true;
                }
            }
            catch { }
            return false;
        }

        private void AddItem(ClipboardItem item)
        {
            // Deduplicate unpinned identical text/link
            if (item.Kind == "Text" || item.Kind == "Link" || item.Kind == "File")
            {
                Items.RemoveAll(delegate(ClipboardItem x) { return !x.Pinned && x.Kind == item.Kind && x.Text == item.Text; });
            }
            Items.Insert(0, item);
            // Keep max 40 unpinned
            int unpinned = 0;
            for (int i = 0; i < Items.Count; i++)
            {
                if (!Items[i].Pinned)
                {
                    unpinned++;
                    if (unpinned > 40)
                    {
                        Items.RemoveAt(i);
                        i--;
                    }
                }
            }
        }

        public void TogglePin(ClipboardItem item)
        {
            item.Pinned = !item.Pinned;
            SavePinned();
        }

        public void Delete(ClipboardItem item)
        {
            Items.Remove(item);
            if (item.Pinned) SavePinned();
        }

        public void ClearUnpinned()
        {
            Items.RemoveAll(delegate(ClipboardItem x) { return !x.Pinned; });
        }

        private void SavePinned()
        {
            _config.PinnedClips = Items.FindAll(delegate(ClipboardItem x) { return x.Pinned; });
            ConfigStore.Save(_config);
        }
    }

    public class QrShareServer
    {
        private TcpListener _listener;
        private Thread _thread;
        private volatile bool _running;
        private string _activeToken = "";
        private string _activeFilePath = "";
        private int _port;

        public string ActiveUrl { get; private set; }
        public string ActiveFileName { get; private set; }
        public bool IsRunning { get { return _running; } }

        public string StartShare(string filePath)
        {
            Stop();
            if (!File.Exists(filePath)) return null;

            string ip = GetLocalLanIp();
            _activeFilePath = filePath;
            ActiveFileName = Path.GetFileName(filePath);
            _activeToken = Guid.NewGuid().ToString("N").Substring(0, 8);

            // TcpListener on IPAddress.Any works on local Wi-Fi without admin URL ACLs
            _listener = new TcpListener(IPAddress.Any, 0);
            _listener.Start();
            _port = ((IPEndPoint)_listener.LocalEndpoint).Port;

            ActiveUrl = string.Format("http://{0}:{1}/s/{2}", ip, _port, _activeToken);
            _running = true;
            _thread = new Thread(ListenLoop);
            _thread.IsBackground = true;
            _thread.Start();
            return ActiveUrl;
        }

        public void Stop()
        {
            _running = false;
            try { if (_listener != null) _listener.Stop(); } catch { }
            _listener = null;
            ActiveUrl = null;
        }

        private void ListenLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(delegate { HandleClient(client); });
                }
                catch
                {
                    if (!_running) break;
                }
            }
        }

        private void HandleClient(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 5000;
                    client.SendTimeout = 30000;
                    NetworkStream ns = client.GetStream();
                    StreamReader sr = new StreamReader(ns, Encoding.ASCII, false, 1024, true);
                    string reqLine = sr.ReadLine();
                    if (string.IsNullOrEmpty(reqLine)) return;
                    // Drain headers
                    string hdr;
                    while (!string.IsNullOrEmpty(hdr = sr.ReadLine())) { }

                    string[] parts = reqLine.Split(' ');
                    string path = parts.Length >= 2 ? parts[1].Split('?')[0] : "/";

                    if (path == "/s/" + _activeToken && File.Exists(_activeFilePath))
                    {
                        string safeName = WebUtility.HtmlEncode(Path.GetFileName(_activeFilePath));
                        long len = new FileInfo(_activeFilePath).Length;
                        string sizeText = len < 1024 * 1024
                            ? (len / 1024.0).ToString("0.0") + " KB"
                            : (len / (1024.0 * 1024.0)).ToString("0.0") + " MB";

                        string html = "<!doctype html><html><head><meta name='viewport' content='width=device-width,initial-scale=1'>"
                            + "<title>NotchFlow Share</title><style>"
                            + "body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:#0a0a0f;color:#fff;font-family:-apple-system,Segoe UI,sans-serif;padding:24px;}"
                            + ".card{background:rgba(255,255,255,.07);border:1px solid rgba(255,255,255,.14);border-radius:26px;padding:30px;max-width:360px;width:100%;text-align:center;backdrop-filter:blur(20px);}"
                            + ".badge{display:inline-block;padding:4px 12px;border-radius:99px;background:rgba(100,180,255,.18);color:#8cc8ff;font-size:12px;margin-bottom:14px;}"
                            + "h1{font-size:18px;margin:0 0 6px;word-break:break-word;}"
                            + "p{color:rgba(255,255,255,.6);font-size:13px;margin:0 0 22px;}"
                            + "a.btn{display:block;padding:14px 20px;border-radius:14px;background:linear-gradient(135deg,#3b82f6,#8b5cf6);color:#fff;text-decoration:none;font-weight:600;}"
                            + "</style></head><body><div class='card'><div class='badge'>NotchFlow Transfer</div>"
                            + "<h1>" + safeName + "</h1><p>" + sizeText + " &bull; Local Wi-Fi</p>"
                            + "<a class='btn' href='/d/" + _activeToken + "'>Download File</a></div></body></html>";

                        byte[] body = Encoding.UTF8.GetBytes(html);
                        byte[] header = Encoding.ASCII.GetBytes(
                            "HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
                        ns.Write(header, 0, header.Length);
                        ns.Write(body, 0, body.Length);
                        ns.Flush();
                    }
                    else if (path == "/d/" + _activeToken && File.Exists(_activeFilePath))
                    {
                        string fileName = Path.GetFileName(_activeFilePath).Replace("\"", "");
                        using (FileStream fs = File.OpenRead(_activeFilePath))
                        {
                            byte[] header = Encoding.ASCII.GetBytes(
                                "HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Disposition: attachment; filename=\"" + fileName + "\"\r\nContent-Length: " + fs.Length + "\r\nConnection: close\r\n\r\n");
                            ns.Write(header, 0, header.Length);
                            fs.CopyTo(ns);
                            ns.Flush();
                        }
                    }
                    else
                    {
                        byte[] nf = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 9\r\nConnection: close\r\n\r\nNot Found");
                        ns.Write(nf, 0, nf.Length);
                        ns.Flush();
                    }
                }
                catch { }
            }
        }

        private static string GetLocalLanIp()
        {
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (UnicastIPAddressInformation addr in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (addr.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            string s = addr.Address.ToString();
                            if (s.StartsWith("192.168.") || s.StartsWith("10.") || s.StartsWith("172."))
                                return s;
                        }
                    }
                }
            }
            catch { }
            return "127.0.0.1";
        }
    }

    public class WeatherInfo
    {
        public string City { get; set; }
        public double TempC { get; set; }
        public double FeelsLikeC { get; set; }
        public int Humidity { get; set; }
        public double WindKmh { get; set; }
        public string Condition { get; set; }
        public string Icon { get; set; }
        public bool Loaded { get; set; }
    }

    public static class WeatherService
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        public static void FetchAsync(string city, double lat, double lon, Action<WeatherInfo> callback)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                    string url = string.Format(
                        System.Globalization.CultureInfo.InvariantCulture,
                        "https://api.open-meteo.com/v1/forecast?latitude={0:0.####}&longitude={1:0.####}&current=temperature_2m,relative_humidity_2m,apparent_temperature,weather_code,wind_speed_10m",
                        lat, lon);
                    using (WebClient wc = new WebClient())
                    {
                        wc.Encoding = Encoding.UTF8;
                        wc.Headers.Add("User-Agent", "NotchFlow/1.0");
                        string raw = wc.DownloadString(url);
                        var dict = Json.Deserialize<Dictionary<string, object>>(raw);
                        if (dict != null && dict.ContainsKey("current"))
                        {
                            var cur = dict["current"] as Dictionary<string, object>;
                            if (cur != null)
                            {
                                WeatherInfo wi = new WeatherInfo();
                                wi.City = city;
                                wi.TempC = ToDouble(cur, "temperature_2m");
                                wi.FeelsLikeC = ToDouble(cur, "apparent_temperature");
                                wi.Humidity = (int)Math.Round(ToDouble(cur, "relative_humidity_2m"));
                                wi.WindKmh = ToDouble(cur, "wind_speed_10m");
                                int code = (int)Math.Round(ToDouble(cur, "weather_code"));
                                string cond, icon;
                                MapWeatherCode(code, out cond, out icon);
                                wi.Condition = cond;
                                wi.Icon = icon;
                                wi.Loaded = true;
                                if (callback != null) callback(wi);
                                return;
                            }
                        }
                    }
                }
                catch { }
                if (callback != null)
                {
                    callback(new WeatherInfo { City = city, Condition = "Offline", Icon = "☁", Loaded = false });
                }
            });
        }

        public static void GeocodeCityAsync(string query, Action<string, double, double> callback)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                    string url = "https://geocoding-api.open-meteo.com/v1/search?count=1&name=" + Uri.EscapeDataString(query);
                    using (WebClient wc = new WebClient())
                    {
                        wc.Encoding = Encoding.UTF8;
                        string raw = wc.DownloadString(url);
                        var dict = Json.Deserialize<Dictionary<string, object>>(raw);
                        if (dict != null && dict.ContainsKey("results"))
                        {
                            var arr = dict["results"] as System.Collections.ArrayList;
                            if (arr != null && arr.Count > 0)
                            {
                                var r = arr[0] as Dictionary<string, object>;
                                if (r != null)
                                {
                                    string name = r.ContainsKey("name") ? Convert.ToString(r["name"]) : query;
                                    double lat = ToDouble(r, "latitude");
                                    double lon = ToDouble(r, "longitude");
                                    if (callback != null) callback(name, lat, lon);
                                }
                            }
                        }
                    }
                }
                catch { }
            });
        }

        private static double ToDouble(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return 0;
            return Convert.ToDouble(d[key], System.Globalization.CultureInfo.InvariantCulture);
        }

        private static void MapWeatherCode(int code, out string cond, out string icon)
        {
            if (code == 0) { cond = "Clear"; icon = "☀"; }
            else if (code <= 2) { cond = "Partly Cloudy"; icon = "⛅"; }
            else if (code == 3) { cond = "Overcast"; icon = "☁"; }
            else if (code == 45 || code == 48) { cond = "Foggy"; icon = "🌫"; }
            else if (code >= 51 && code <= 67) { cond = "Rain"; icon = "🌧"; }
            else if (code >= 71 && code <= 77) { cond = "Snow"; icon = "❄"; }
            else if (code >= 80 && code <= 82) { cond = "Showers"; icon = "🌦"; }
            else if (code >= 95) { cond = "Storm"; icon = "⛈"; }
            else { cond = "Fair"; icon = "🌤"; }
        }
    }
}
