using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace NotchFlow
{
    public class LyricLine
    {
        public TimeSpan Time { get; set; }
        public string Text { get; set; }
    }

    public class MediaSnapshot
    {
        public bool HasSession { get; set; }
        public bool IsPlaying { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Album { get; set; }
        public string SourceApp { get; set; }
        public TimeSpan Position { get; set; }
        public TimeSpan Duration { get; set; }
        public BitmapImage Artwork { get; set; }
        public string TrackKey { get; set; }
    }

    public class MediaService
    {
        private GlobalSystemMediaTransportControlsSessionManager _manager;
        private bool _initAttempted;
        private string _lastTrackKey = "";
        private BitmapImage _cachedArtwork;
        private string _lyricsTrackKey = "";
        private List<LyricLine> _lyrics = new List<LyricLine>();
        private bool _lyricsLoading;
        private readonly object _lock = new object();

        public MediaSnapshot Current { get; private set; }
        public List<LyricLine> Lyrics { get { lock (_lock) { return new List<LyricLine>(_lyrics); } } }
        public bool LyricsLoading { get { return _lyricsLoading; } }

        public MediaService()
        {
            Current = new MediaSnapshot
            {
                HasSession = false,
                Title = "Nothing Playing",
                Artist = "Play music in Spotify, YouTube or VLC",
                SourceApp = ""
            };
        }

        public void EnsureInitAsync()
        {
            if (_initAttempted) return;
            _initAttempted = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var op = GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                    _manager = WaitAsyncOp(op);
                }
                catch { }
            });
        }

        public MediaSnapshot Poll()
        {
            EnsureInitAsync();
            if (_manager == null) return Current;
            try
            {
                GlobalSystemMediaTransportControlsSession session = _manager.GetCurrentSession();
                if (session == null)
                {
                    Current = new MediaSnapshot
                    {
                        HasSession = false,
                        Title = "Nothing Playing",
                        Artist = "Play music in Spotify, YouTube or VLC",
                        SourceApp = ""
                    };
                    return Current;
                }

                MediaSnapshot snap = new MediaSnapshot();
                snap.HasSession = true;
                snap.SourceApp = CleanSourceApp(session.SourceAppUserModelId);

                var pb = session.GetPlaybackInfo();
                snap.IsPlaying = pb != null && pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

                var tl = session.GetTimelineProperties();
                if (tl != null)
                {
                    snap.Position = tl.Position;
                    snap.Duration = tl.EndTime - tl.StartTime;
                    if (snap.Duration < TimeSpan.Zero) snap.Duration = TimeSpan.Zero;
                    if (snap.IsPlaying && tl.LastUpdatedTime != DateTimeOffset.MinValue)
                    {
                        TimeSpan elapsed = DateTimeOffset.UtcNow - tl.LastUpdatedTime.ToUniversalTime();
                        if (elapsed > TimeSpan.Zero && elapsed < TimeSpan.FromMinutes(15))
                            snap.Position += elapsed;
                    }
                    if (snap.Duration > TimeSpan.Zero && snap.Position > snap.Duration)
                        snap.Position = snap.Duration;
                }

                var propsOp = session.TryGetMediaPropertiesAsync();
                var props = WaitAsyncOp(propsOp);
                if (props != null)
                {
                    snap.Title = string.IsNullOrWhiteSpace(props.Title) ? "Unknown Track" : props.Title.Trim();
                    snap.Artist = string.IsNullOrWhiteSpace(props.Artist) ? snap.SourceApp : props.Artist.Trim();
                    snap.Album = props.AlbumTitle ?? "";
                    snap.TrackKey = snap.Title + "|" + snap.Artist;

                    if (snap.TrackKey != _lastTrackKey)
                    {
                        _lastTrackKey = snap.TrackKey;
                        _cachedArtwork = null;
                        if (props.Thumbnail != null)
                        {
                            try
                            {
                                var streamOp = props.Thumbnail.OpenReadAsync();
                                IRandomAccessStreamWithContentType stream = WaitAsyncOp(streamOp);
                                if (stream != null)
                                {
                                    uint len = (uint)stream.Size;
                                    if (len > 0 && len < 8 * 1024 * 1024)
                                    {
                                        DataReader reader = new DataReader(stream.GetInputStreamAt(0));
                                        WaitAsyncOp(reader.LoadAsync(len));
                                        byte[] bytes = new byte[len];
                                        reader.ReadBytes(bytes);
                                        reader.Dispose();

                                        BitmapImage bmp = new BitmapImage();
                                        bmp.BeginInit();
                                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                                        bmp.StreamSource = new MemoryStream(bytes);
                                        bmp.DecodePixelWidth = 180;
                                        bmp.EndInit();
                                        bmp.Freeze();
                                        _cachedArtwork = bmp;
                                    }
                                    stream.Dispose();
                                }
                            }
                            catch { }
                        }
                    }
                    snap.Artwork = _cachedArtwork;
                }

                Current = snap;
                return snap;
            }
            catch
            {
                return Current;
            }
        }

        public void TogglePlayPause()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (_manager != null)
                    {
                        var s = _manager.GetCurrentSession();
                        if (s != null)
                        {
                            WaitAsyncOp(s.TryTogglePlayPauseAsync());
                            return;
                        }
                    }
                }
                catch { }
                NativeInterop.SendMediaKey(NativeInterop.VK_MEDIA_PLAY_PAUSE);
            });
        }

        public void NextTrack()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (_manager != null)
                    {
                        var s = _manager.GetCurrentSession();
                        if (s != null)
                        {
                            WaitAsyncOp(s.TrySkipNextAsync());
                            return;
                        }
                    }
                }
                catch { }
                NativeInterop.SendMediaKey(NativeInterop.VK_MEDIA_NEXT_TRACK);
            });
        }

        public void PrevTrack()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (_manager != null)
                    {
                        var s = _manager.GetCurrentSession();
                        if (s != null)
                        {
                            WaitAsyncOp(s.TrySkipPreviousAsync());
                            return;
                        }
                    }
                }
                catch { }
                NativeInterop.SendMediaKey(NativeInterop.VK_MEDIA_PREV_TRACK);
            });
        }

        public void SeekTo(TimeSpan pos)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (_manager != null)
                    {
                        var s = _manager.GetCurrentSession();
                        if (s != null)
                        {
                            WaitAsyncOp(s.TryChangePlaybackPositionAsync(pos.Ticks));
                        }
                    }
                }
                catch { }
            });
        }

        public void EnsureLyricsForCurrent()
        {
            MediaSnapshot snap = Current;
            if (!snap.HasSession || string.IsNullOrWhiteSpace(snap.Title)) return;
            if (snap.TrackKey == _lyricsTrackKey) return;
            _lyricsTrackKey = snap.TrackKey;
            _lyricsLoading = true;
            lock (_lock) { _lyrics.Clear(); }

            string title = snap.Title;
            string artist = snap.Artist;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<LyricLine> parsed = new List<LyricLine>();
                try
                {
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                    string url = "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(title)
                               + "&artist_name=" + Uri.EscapeDataString(artist);
                    using (WebClient wc = new WebClient())
                    {
                        wc.Encoding = Encoding.UTF8;
                        wc.Headers.Add("User-Agent", "NotchFlow/1.0");
                        string raw = wc.DownloadString(url);
                        var ser = new JavaScriptSerializer();
                        var dict = ser.Deserialize<Dictionary<string, object>>(raw);
                        if (dict != null && dict.ContainsKey("syncedLyrics") && dict["syncedLyrics"] != null)
                        {
                            string lrc = Convert.ToString(dict["syncedLyrics"]);
                            parsed = ParseLrc(lrc);
                        }
                        else if (dict != null && dict.ContainsKey("plainLyrics") && dict["plainLyrics"] != null)
                        {
                            string plain = Convert.ToString(dict["plainLyrics"]);
                            string[] lines = plain.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                            foreach (string ln in lines)
                                parsed.Add(new LyricLine { Time = TimeSpan.Zero, Text = ln.Trim() });
                        }
                    }
                }
                catch { }
                lock (_lock)
                {
                    _lyrics = parsed;
                    _lyricsLoading = false;
                }
            });
        }

        private static List<LyricLine> ParseLrc(string lrc)
        {
            List<LyricLine> list = new List<LyricLine>();
            Regex rx = new Regex(@"\[(\d+):(\d+(?:\.\d+)?)\]\s*(.*)");
            string[] lines = lrc.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string line in lines)
            {
                Match m = rx.Match(line);
                if (m.Success)
                {
                    int min = int.Parse(m.Groups[1].Value);
                    double sec = double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
                    string txt = m.Groups[3].Value.Trim();
                    if (!string.IsNullOrEmpty(txt))
                    {
                        list.Add(new LyricLine { Time = TimeSpan.FromSeconds(min * 60 + sec), Text = txt });
                    }
                }
            }
            return list;
        }

        private static string CleanSourceApp(string aumid)
        {
            if (string.IsNullOrEmpty(aumid)) return "Media";
            string s = aumid;
            int idx = s.LastIndexOf('\\');
            if (idx >= 0) s = s.Substring(idx + 1);
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            if (s.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0) return "Spotify";
            if (s.IndexOf("Chrome", StringComparison.OrdinalIgnoreCase) >= 0) return "Chrome";
            if (s.IndexOf("Edge", StringComparison.OrdinalIgnoreCase) >= 0) return "Edge";
            if (s.IndexOf("Brave", StringComparison.OrdinalIgnoreCase) >= 0) return "Brave";
            if (s.IndexOf("Firefox", StringComparison.OrdinalIgnoreCase) >= 0) return "Firefox";
            if (s.IndexOf("AppleMusic", StringComparison.OrdinalIgnoreCase) >= 0) return "Apple Music";
            if (s.IndexOf("vlc", StringComparison.OrdinalIgnoreCase) >= 0) return "VLC";
            if (s.Length > 18) s = s.Substring(0, 18);
            return s;
        }

        private static T WaitAsyncOp<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            ManualResetEvent ev = new ManualResetEvent(false);
            op.Completed = delegate { ev.Set(); };
            ev.WaitOne(1500);
            if (op.Status == Windows.Foundation.AsyncStatus.Completed)
                return op.GetResults();
            return default(T);
        }
    }
}
