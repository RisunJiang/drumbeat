using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using NAudio.Wave;

namespace DrumBeat
{
    // One drum hit: time in milliseconds from the start, and which track.
    class Note
    {
        public int TimeMs;
        public string Track; // drum / cymbal / gong / snare
        public bool Played;
    }

    class Score
    {
        public string Title = "未命名";
        public List<Note> Notes = new List<Note>();

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# 鼓点谱 v2");
            sb.AppendLine("# 每行一个鼓点：间隔毫秒 轨道名。间隔 = 距上一个鼓点的时间，第一行距开始。");
            sb.AppendLine("# 轨道：drum=鼓 cymbal=镲 gong=锣 snare=小鼓。同时敲的两个鼓点，第二个间隔写 0。");
            sb.AppendLine("# 用记事本就能改：改某一行间隔，后面整体平移；删行删鼓点，加行加鼓点。");
            sb.AppendLine("title: " + Title);
            sb.AppendLine("bpm: " + BpmEstimate().ToString("0", CultureInfo.InvariantCulture));
            int prev = 0;
            foreach (var n in Notes.OrderBy(n => n.TimeMs))
            {
                sb.AppendLine((n.TimeMs - prev) + " " + n.Track);
                prev = n.TimeMs;
            }
            return sb.ToString();
        }

        public static Score Parse(string text)
        {
            var s = new Score();
            bool delta = text.Contains("鼓点谱 v2"); // v1 files used absolute times
            int clock = 0;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                if (line.StartsWith("title:"))
                {
                    s.Title = line.Substring(6).Trim();
                    continue;
                }
                if (line.StartsWith("bpm:")) continue; // recomputed, not trusted
                var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && int.TryParse(parts[0], out int ms))
                {
                    string track = parts[1].ToLowerInvariant();
                    if (track == "drum" || track == "cymbal" || track == "gong" || track == "snare")
                    {
                        clock = delta ? clock + Math.Max(0, ms) : ms;
                        s.Notes.Add(new Note { TimeMs = clock, Track = track });
                    }
                }
            }
            s.Notes = s.Notes.OrderBy(n => n.TimeMs).ToList();
            return s;
        }

        // BPM from the main track (drum; falls back to all notes):
        // median gap between neighbouring hits, folded into 40-240.
        public double BpmEstimate()
        {
            var times = Notes.Where(n => n.Track == "drum").Select(n => n.TimeMs).ToList();
            if (times.Count < 4) times = Notes.Select(n => n.TimeMs).ToList();
            if (times.Count < 2) return 0;
            var gaps = new List<int>();
            for (int i = 1; i < times.Count; i++)
            {
                int g = times[i] - times[i - 1];
                if (g >= 150 && g <= 3000) gaps.Add(g);
            }
            if (gaps.Count == 0) return 0;
            gaps.Sort();
            double median = gaps[gaps.Count / 2];
            double bpm = 60000.0 / median;
            while (bpm < 40) bpm *= 2;
            while (bpm > 240) bpm /= 2;
            return bpm;
        }
    }

    // Synthesized instrument sounds, generated once as PCM samples.
    static class Sounds
    {
        static readonly Dictionary<string, byte[]> Cache = new Dictionary<string, byte[]>();
        public const int SampleRate = 44100;

        public static void Play(string track)
        {
            // Background thread: a slow or hung audio device must never
            // freeze the window (the "未响应" Jiang saw).
            System.Threading.ThreadPool.QueueUserWorkItem(state =>
            {
                try
                {
                    byte[] pcm = Get(track);
                    var stream = new RawSourceWaveStream(new MemoryStream(pcm),
                        new WaveFormat(SampleRate, 16, 1));
                    var output = new WaveOutEvent();
                    output.Init(stream);
                    output.PlaybackStopped += (s, e) => { output.Dispose(); stream.Dispose(); };
                    output.Play();
                }
                catch { /* no audio device: stay silent rather than crash */ }
            });
        }

        static byte[] Get(string track)
        {
            if (Cache.TryGetValue(track, out var b)) return b;
            double seconds = track == "gong" ? 2.5 : track == "cymbal" ? 1.2 : 0.5;
            int count = (int)(SampleRate * seconds);
            var samples = new double[count];
            var rnd = new Random(12345);
            double phase = 0;
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / SampleRate;
                double v = 0;
                switch (track)
                {
                    case "drum": // low sine thump, pitch drops
                    {
                        double freq = 150 * Math.Exp(-t * 18) + 45;
                        phase += 2 * Math.PI * freq / SampleRate;
                        v = Math.Sin(phase) * Math.Exp(-t * 9);
                        break;
                    }
                    case "snare": // noise burst + body tone
                        v = (rnd.NextDouble() * 2 - 1) * Math.Exp(-t * 28)
                          + Math.Sin(2 * Math.PI * 190 * t) * Math.Exp(-t * 40) * 0.6;
                        break;
                    case "cymbal": // bright metallic noise, long shimmer
                    {
                        double noise = rnd.NextDouble() * 2 - 1;
                        v = noise * Math.Exp(-t * 6) * 0.5
                          + Math.Sin(2 * Math.PI * 6200 * t) * Math.Exp(-t * 9) * 0.15
                          + Math.Sin(2 * Math.PI * 8400 * t) * Math.Exp(-t * 12) * 0.1;
                        break;
                    }
                    case "gong": // inharmonic partials, slow swell and decay
                    {
                        double env = Math.Min(1, t * 30) * Math.Exp(-t * 1.6);
                        v = env * (Math.Sin(2 * Math.PI * 98 * t) * 0.5
                                 + Math.Sin(2 * Math.PI * 147 * t) * 0.35
                                 + Math.Sin(2 * Math.PI * 221 * t) * 0.25
                                 + Math.Sin(2 * Math.PI * 331 * t) * 0.18
                                 + Math.Sin(2 * Math.PI * 466 * t) * 0.1);
                        break;
                    }
                }
                samples[i] = Math.Max(-1, Math.Min(1, v));
            }
            var bytes = new byte[count * 2];
            for (int i = 0; i < count; i++)
            {
                short s = (short)(samples[i] * 30000);
                bytes[i * 2] = (byte)(s & 0xff);
                bytes[i * 2 + 1] = (byte)((s >> 8) & 0xff);
            }
            Cache[track] = bytes;
            return bytes;
        }
    }

    class MainForm : Form
    {
        Score score = new Score();
        string currentFile = null;

        // recording
        bool recording;
        readonly Stopwatch recordClock = new Stopwatch();
        bool recordStarted;

        // playback
        bool playing;
        readonly Stopwatch playClock = new Stopwatch();
        readonly Timer timer = new Timer { Interval = 15 };

        CanvasPanel canvas;
        TextBox editor;
        Panel editorFrame;
        Label status;
        Label modeBanner;
        bool editMode; // true = typing in editor, false = drumming keys live
        Button btnRecord, btnPlay, btnStop;

        static readonly string[] Tracks = { "drum", "snare", "cymbal", "gong" };
        static readonly Dictionary<string, string> TrackNames = new Dictionary<string, string>
        {
            { "drum", "鼓（空格）" }, { "snare", "小鼓（F）" },
            { "cymbal", "镲（J）" }, { "gong", "锣（K）" }
        };
        static readonly Dictionary<string, Color> TrackColors = new Dictionary<string, Color>
        {
            { "drum", Color.OrangeRed }, { "snare", Color.Gold },
            { "cymbal", Color.DeepSkyBlue }, { "gong", Color.MediumPurple }
        };
        const int TargetX = 180;          // the vertical line notes must cross
        const double PxPerMs = 0.25;      // scroll speed: 250 px per second

        public MainForm()
        {
            Text = "鼓点记录器 v2（小体积版）";
            Width = 1100; Height = 760;
            KeyPreview = true;
            Font = new Font("Microsoft YaHei UI", 10);

            // Explicit rows so the order can never flip: buttons, mode
            // banner, staff, editor, status.
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 300));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

            var top = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(6, 4, 6, 4) };
            btnRecord = MakeButton("● 开始录制", (s, e) => StartRecording());
            btnPlay = MakeButton("▶ 播放", (s, e) => StartPlayback());
            btnStop = MakeButton("■ 停止", (s, e) => StopAll());
            top.Controls.Add(btnRecord);
            top.Controls.Add(btnPlay);
            top.Controls.Add(btnStop);
            top.Controls.Add(MakeButton("打开谱子", (s, e) => OpenScore()));
            top.Controls.Add(MakeButton("保存谱子", (s, e) => SaveScore()));
            top.Controls.Add(MakeButton("量化到节拍", (s, e) => Quantize()));
            top.Controls.Add(MakeButton("选 MP3 比对节奏", (s, e) => CompareMp3()));
            layout.Controls.Add(top, 0, 0);

            modeBanner = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Microsoft YaHei UI", 12, FontStyle.Bold),
                Padding = new Padding(10, 0, 0, 0)
            };
            layout.Controls.Add(modeBanner, 0, 1);

            canvas = new CanvasPanel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(24, 24, 32) };
            canvas.Paint += PaintCanvas;
            canvas.MouseDown += (s, e) => canvas.Focus();
            canvas.GotFocus += (s, e) => SetEditMode(false);
            layout.Controls.Add(canvas, 0, 2);

            editor = new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 11), AcceptsReturn = true
            };
            editor.TextChanged += (s, e) =>
            {
                if (recording || playing) return;
                score = Score.Parse(editor.Text);
                UpdateStatus();
                canvas.Invalidate();
            };
            editor.GotFocus += (s, e) => SetEditMode(true);
            editorFrame = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4), BackColor = Color.LightGray };
            editorFrame.Controls.Add(editor);
            layout.Controls.Add(editorFrame, 0, 3);

            status = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 0, 0),
                Text = "空格=鼓  F=小鼓  J=镲  K=锣。点“开始录制”后敲键打拍子，点“停止”结束。"
            };
            layout.Controls.Add(status, 0, 4);

            Controls.Add(layout);

            KeyDown += OnKeyDown;
            timer.Tick += (s, e) => Tick();
            timer.Start();
            RefreshEditor();
            SetEditMode(false);
            Shown += (s, e) => canvas.Focus();
        }

        // One obvious indicator, three places: the banner, the staff
        // border/corner tag, and the editor frame colour.
        void SetEditMode(bool edit)
        {
            editMode = edit;
            if (edit)
            {
                modeBanner.BackColor = Color.FromArgb(230, 126, 0);
                modeBanner.ForeColor = Color.White;
                modeBanner.Text = "【编辑模式】现在敲键是打字，不出鼓声。要击鼓，点上方深色谱线区。";
                editorFrame.BackColor = Color.FromArgb(230, 126, 0);
            }
            else
            {
                modeBanner.BackColor = Color.FromArgb(34, 139, 34);
                modeBanner.ForeColor = Color.White;
                modeBanner.Text = "【击鼓模式】空格=鼓  F=小鼓  J=镲  K=锣，都有效。要改谱子，点下方编辑框。";
                editorFrame.BackColor = Color.LightGray;
            }
            canvas.Invalidate();
        }

        Button MakeButton(string text, EventHandler onClick)
        {
            // TabStop off + focus handed back to the staff after every
            // click, so Space can never re-trigger the button instead
            // of hitting the drum.
            var b = new Button { Text = text, AutoSize = true, Height = 34, Margin = new Padding(3), TabStop = false };
            b.Click += (s, e) => { onClick(s, e); canvas.Focus(); };
            return b;
        }

        void UpdateStatus(string extra = null)
        {
            double bpm = score.BpmEstimate();
            status.Text = (extra != null ? extra + "  " : "")
                + $"鼓点 {score.Notes.Count} 个"
                + (bpm > 0 ? $"，估计 BPM {bpm:0}" : "")
                + "。空格=鼓 F=小鼓 J=镲 K=锣。";
        }

        void RefreshEditor()
        {
            editor.Text = score.ToText();
            UpdateStatus();
            canvas.Invalidate();
        }

        void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (editor.Focused) return; // typing in the text editor is not drumming
            string track = null;
            if (e.KeyCode == Keys.Space) track = "drum";
            else if (e.KeyCode == Keys.F) track = "snare";
            else if (e.KeyCode == Keys.J) track = "cymbal";
            else if (e.KeyCode == Keys.K) track = "gong";
            if (track == null) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (!canvas.Focused) canvas.Focus();
            Sounds.Play(track);
            if (recording)
            {
                if (!recordStarted)
                {
                    recordStarted = true;
                    recordClock.Restart();
                    score.Notes.Add(new Note { TimeMs = 0, Track = track });
                }
                else
                {
                    score.Notes.Add(new Note
                    {
                        TimeMs = (int)recordClock.ElapsedMilliseconds,
                        Track = track
                    });
                }
                UpdateStatus("录制中…");
                canvas.Invalidate();
            }
        }

        void StartRecording()
        {
            StopAll();
            score = new Score();
            recording = true;
            recordStarted = false;
            recordClock.Reset();
            UpdateStatus("录制中：敲第一个键开始计时。");
            canvas.Focus();
        }

        void StartPlayback()
        {
            StopAll();
            score = Score.Parse(editor.Text);
            if (score.Notes.Count == 0) { UpdateStatus("谱子是空的，先录一段或打开谱子。"); return; }
            foreach (var n in score.Notes) n.Played = false;
            playing = true;
            playClock.Restart();
            UpdateStatus("播放中…");
            canvas.Focus();
        }

        void StopAll()
        {
            if (recording)
            {
                recording = false;
                recordClock.Stop();
                RefreshEditor();
            }
            playing = false;
            playClock.Stop();
            canvas.Invalidate();
        }

        void Tick()
        {
            if (playing)
            {
                long now = playClock.ElapsedMilliseconds;
                foreach (var n in score.Notes)
                {
                    if (!n.Played && now >= n.TimeMs)
                    {
                        n.Played = true;
                        Sounds.Play(n.Track);
                    }
                }
                int last = score.Notes.Count > 0 ? score.Notes.Max(n => n.TimeMs) : 0;
                if (now > last + 1500) { playing = false; UpdateStatus("播放完毕。"); }
                canvas.Invalidate();
            }
            else if (recording && recordStarted)
            {
                canvas.Invalidate();
            }
        }

        void PaintCanvas(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            int w = canvas.Width, h = canvas.Height;
            int laneH = h / Tracks.Length;

            long nowMs = playing ? playClock.ElapsedMilliseconds
                : recording && recordStarted ? recordClock.ElapsedMilliseconds : -1;

            for (int i = 0; i < Tracks.Length; i++)
            {
                int y = i * laneH;
                using (var pen = new Pen(Color.FromArgb(60, 60, 75)))
                    g.DrawLine(pen, 0, y + laneH / 2, w, y + laneH / 2);
                using (var brush = new SolidBrush(Color.LightGray))
                    g.DrawString(TrackNames[Tracks[i]], Font, brush, 8, y + 6);
            }

            // target line
            using (var pen = new Pen(Color.White, 2))
                g.DrawLine(pen, TargetX, 0, TargetX, h);

            if (nowMs < 0)
            {
                // idle: show the whole score statically from the target line
                foreach (var n in score.Notes)
                {
                    int x = TargetX + (int)(n.TimeMs * PxPerMs);
                    if (x > w) continue;
                    DrawNote(g, n, x, laneH, false);
                }
            }
            else
            {
                foreach (var n in score.Notes)
                {
                    int x = TargetX + (int)((n.TimeMs - nowMs) * PxPerMs);
                    if (x < -30 || x > w + 30) continue;
                    bool hit = Math.Abs(n.TimeMs - nowMs) < 60;
                    DrawNote(g, n, x, laneH, hit);
                }
            }

            // Mode frame: green border + tag = drumming live,
            // orange = editing, keys type instead.
            Color modeColor = editMode ? Color.FromArgb(230, 126, 0) : Color.FromArgb(46, 204, 113);
            using (var pen = new Pen(modeColor, 4))
                g.DrawRectangle(pen, 2, 2, w - 5, h - 5);
            string pill = editMode ? "编辑中 · 击鼓无效" : "击鼓有效";
            using (var f = new Font("Microsoft YaHei UI", 11, FontStyle.Bold))
            {
                SizeF sz = g.MeasureString(pill, f);
                var rect = new RectangleF(w - sz.Width - 28, 10, sz.Width + 16, sz.Height + 8);
                using (var brush = new SolidBrush(modeColor))
                    g.FillRectangle(brush, rect);
                using (var brush = new SolidBrush(Color.White))
                    g.DrawString(pill, f, brush, rect.X + 8, rect.Y + 4);
            }
        }

        void DrawNote(Graphics g, Note n, int x, int laneH, bool hit)
        {
            int lane = Array.IndexOf(Tracks, n.Track);
            int cy = lane * laneH + laneH / 2;
            int r = hit ? 17 : 13;
            using (var brush = new SolidBrush(TrackColors[n.Track]))
                g.FillEllipse(brush, x - r, cy - r, r * 2, r * 2);
            if (hit)
                using (var pen = new Pen(Color.White, 3))
                    g.DrawEllipse(pen, x - r - 3, cy - r - 3, (r + 3) * 2, (r + 3) * 2);
        }

        void OpenScore()
        {
            using (var dlg = new OpenFileDialog { Filter = "鼓点谱 (*.txt)|*.txt|所有文件|*.*" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                currentFile = dlg.FileName;
                score = Score.Parse(File.ReadAllText(currentFile, Encoding.UTF8));
                RefreshEditor();
                UpdateStatus("已打开 " + Path.GetFileName(currentFile));
            }
        }

        void SaveScore()
        {
            if (recording || playing) StopAll(); // flush recorded notes first
            score = Score.Parse(editor.Text);
            using (var dlg = new SaveFileDialog
            {
                Filter = "鼓点谱 (*.txt)|*.txt|所有文件|*.*",
                FileName = currentFile != null ? Path.GetFileName(currentFile) : "我的鼓点.txt"
            })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                currentFile = dlg.FileName;
                File.WriteAllText(currentFile, score.ToText(), Encoding.UTF8);
                UpdateStatus("已保存 " + Path.GetFileName(currentFile));
            }
        }

        // Snap every hit to the nearest beat grid implied by the BPM.
        void Quantize()
        {
            score = Score.Parse(editor.Text);
            double bpm = score.BpmEstimate();
            if (bpm <= 0) { UpdateStatus("鼓点太少，算不出 BPM，没法量化。"); return; }
            double beatMs = 60000.0 / bpm;
            double grid = beatMs / 2; // eighth notes
            foreach (var n in score.Notes)
                n.TimeMs = (int)Math.Round(Math.Round(n.TimeMs / grid) * grid);
            score.Notes = score.Notes
                .GroupBy(n => n.TimeMs + "|" + n.Track).Select(gr => gr.First())
                .OrderBy(n => n.TimeMs).ToList();
            RefreshEditor();
            UpdateStatus($"已按 BPM {bpm:0} 的八分音符网格量化。");
        }

        // Result dialog with larger text than the system MessageBox
        // (about 9pt), whose font size cannot be changed.
        void ShowResultDialog(string title, string text)
        {
            using (var dlg = new Form())
            {
                var font = new Font("Microsoft YaHei UI", 13);
                dlg.Text = title;
                dlg.Font = font;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;

                var label = new Label
                {
                    Text = text,
                    Font = font,
                    AutoSize = true,
                    Location = new Point(18, 16)
                };
                dlg.Controls.Add(label);

                var ok = new Button
                {
                    Text = "确定",
                    Font = font,
                    DialogResult = DialogResult.OK,
                    Size = new Size(110, 40)
                };
                dlg.Controls.Add(ok);
                dlg.AcceptButton = ok;

                Size textSize = TextRenderer.MeasureText(text, font);
                dlg.ClientSize = new Size(
                    Math.Max(textSize.Width + 36, 560),
                    textSize.Height + 96);
                ok.Location = new Point(dlg.ClientSize.Width - ok.Width - 18,
                    dlg.ClientSize.Height - ok.Height - 14);
                dlg.ShowDialog(this);
            }
        }

        // Three-part result dialog: verdict banner on top, numbers as an
        // aligned table in the middle, file/standard as grey footer.
        void ShowCompareDialog(CompareResult r)
        {
            Color verdictColor = r.Verdict == "一致" ? Color.FromArgb(34, 139, 34)
                : r.Verdict == "接近" ? Color.FromArgb(230, 126, 0)
                : Color.FromArgb(192, 40, 40);
            string verdictMark = r.Verdict == "一致" ? "✓ " : r.Verdict == "接近" ? "≈ " : "✕ ";

            using (var dlg = new Form())
            {
                dlg.Text = "MP3 节奏比对";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.ClientSize = new Size(660, 440);
                dlg.Font = new Font("Microsoft YaHei UI", 13);

                var banner = new Panel { Dock = DockStyle.Top, Height = 96, BackColor = verdictColor };
                banner.Controls.Add(new Label
                {
                    Text = verdictMark + r.Verdict,
                    Font = new Font("Microsoft YaHei UI", 22, FontStyle.Bold),
                    ForeColor = Color.White,
                    AutoSize = true,
                    Location = new Point(18, 8)
                });
                banner.Controls.Add(new Label
                {
                    Text = r.Relation,
                    Font = new Font("Microsoft YaHei UI", 13),
                    ForeColor = Color.White,
                    AutoSize = true,
                    Location = new Point(20, 56)
                });
                dlg.Controls.Add(banner);

                // table header
                AddCell(dlg, "", 24, 112, 150, 11, Color.Gray, false, false);
                AddCell(dlg, "BPM", 190, 112, 110, 11, Color.Gray, false, true);
                AddCell(dlg, "每拍", 320, 112, 110, 11, Color.Gray, false, true);
                AddCell(dlg, "倍数", 450, 112, 110, 11, Color.Gray, false, true);
                // rows
                AddCell(dlg, "你的谱子", 24, 144, 150, 14, Color.Black, false, false);
                AddCell(dlg, r.ScoreBpm.ToString("0.0"), 190, 142, 110, 16, Color.Black, true, true);
                AddCell(dlg, (60.0 / r.ScoreBpm).ToString("0.00") + " 秒", 320, 142, 110, 16, Color.Black, true, true);
                AddCell(dlg, "MP3", 24, 188, 150, 14, Color.Black, false, false);
                AddCell(dlg, r.Mp3Bpm.ToString("0.0"), 190, 186, 110, 16, Color.Black, true, true);
                AddCell(dlg, (60.0 / r.Mp3Bpm).ToString("0.00") + " 秒", 320, 186, 110, 16, Color.Black, true, true);
                AddCell(dlg, r.Ratio.ToString("0.00") + "×", 450, 186, 110, 16, Color.Black, true, true);
                AddCell(dlg, "折算后相差", 24, 238, 150, 14, Color.Black, false, false);
                AddCell(dlg, r.FoldedDiffPct.ToString("0.0") + "%", 190, 236, 110, 16, verdictColor, true, true);

                var line = new Panel
                {
                    Location = new Point(24, 286),
                    Size = new Size(612, 1),
                    BackColor = Color.LightGray
                };
                dlg.Controls.Add(line);

                AddCell(dlg, r.FileName, 24, 300, 612, 10.5f, Color.Gray, false, false);
                AddCell(dlg, "标准：相差 <2% 一致，<5% 接近（双倍/半速按同一脉搏折算）",
                    24, 328, 612, 10.5f, Color.Gray, false, false);

                var ok = new Button
                {
                    Text = "确定",
                    Font = new Font("Microsoft YaHei UI", 13),
                    DialogResult = DialogResult.OK,
                    Size = new Size(110, 40),
                    Location = new Point(660 - 110 - 24, 440 - 40 - 18)
                };
                dlg.Controls.Add(ok);
                dlg.AcceptButton = ok;
                dlg.ShowDialog(this);
            }
        }

        void AddCell(Form dlg, string text, int x, int y, int width,
            float fontSize, Color color, bool bold, bool rightAlign)
        {
            dlg.Controls.Add(new Label
            {
                Text = text,
                Font = new Font("Microsoft YaHei UI", fontSize,
                    bold ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = color,
                Location = new Point(x, y),
                Size = new Size(width, 30),
                TextAlign = rightAlign ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft
            });
        }

        // ---- MP3 rhythm comparison ----
        // Decode the MP3, build an onset-strength curve (how much the sound
        // suddenly gets louder, 10 ms steps), and measure its tempo by
        // autocorrelation. Verdict is by BPM only.
        void CompareMp3()
        {
            score = Score.Parse(editor.Text);
            if (score.Notes.Count < 4) { UpdateStatus("先录或打开一段至少 4 个鼓点的谱子，再比对 MP3。"); return; }
            using (var dlg = new OpenFileDialog { Filter = "MP3 (*.mp3)|*.mp3|所有文件|*.*" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string path = dlg.FileName;
                Score snapshot = score;
                UpdateStatus("正在分析 MP3…（界面可以继续用）");
                // Background thread: analysis must not freeze the window.
                System.Threading.ThreadPool.QueueUserWorkItem(state =>
                {
                    try
                    {
                        CompareResult result = Mp3Compare.Analyze(path, snapshot);
                        BeginInvoke(new Action(() =>
                        {
                            ShowCompareDialog(result);
                            UpdateStatus("比对完成。");
                        }));
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke(new Action(() =>
                        {
                            ShowResultDialog("MP3 节奏比对", "分析失败：" + ex.Message);
                            UpdateStatus();
                        }));
                    }
                });
            }
        }
    }

    class CompareResult
    {
        public string FileName;
        public double ScoreBpm;
        public double Mp3Bpm;
        public double Ratio;        // Mp3Bpm / ScoreBpm
        public double FoldedDiffPct;
        public string Verdict;      // 一致 / 接近 / 不一致
        public string Relation;     // one plain sentence
    }

    static class Mp3Compare
    {
        public static CompareResult Analyze(string path, Score score)
        {
            // 1) decode to mono samples
            var samples = new List<float>();
            int sampleRate;
            using (var reader = new MediaFoundationReader(path))
            {
                sampleRate = reader.WaveFormat.SampleRate;
                var provider = reader.ToSampleProvider();
                var buffer = new float[sampleRate];
                int read;
                while ((read = provider.Read(buffer, 0, buffer.Length)) > 0)
                {
                    int channels = reader.WaveFormat.Channels;
                    for (int i = 0; i + channels - 1 < read; i += channels)
                    {
                        float sum = 0;
                        for (int c = 0; c < channels; c++) sum += buffer[i + c];
                        samples.Add(sum / channels);
                    }
                }
            }
            if (samples.Count < sampleRate) throw new Exception("文件太短或解码失败。");

            // 2) onset envelope: positive energy jump every 10 ms
            int hop = sampleRate / 100;
            int frames = samples.Count / hop;
            var energy = new double[frames];
            for (int f = 0; f < frames; f++)
            {
                double sum = 0;
                int start = f * hop;
                for (int i = 0; i < hop && start + i < samples.Count; i++)
                    sum += samples[start + i] * samples[start + i];
                energy[f] = Math.Sqrt(sum / hop);
            }
            var onset = new double[frames];
            for (int f = 1; f < frames; f++)
                onset[f] = Math.Max(0, energy[f] - energy[f - 1]);
            double mean = onset.Average();
            double sd = Math.Sqrt(onset.Select(v => (v - mean) * (v - mean)).Average()) + 1e-9;
            for (int f = 0; f < frames; f++) onset[f] = (onset[f] - mean) / sd;

            // 3) MP3 tempo on its own: autocorrelation of the onset envelope.
            //    Lag range 0.25-1.5 s = 40-240 BPM. Prefer lags whose half
            //    also correlates, to avoid locking onto double/half tempo.
            double mp3Bpm = 0;
            {
                int minLag = 25, maxLag = Math.Min(150, frames / 2);
                var corr = new double[maxLag + 1];
                for (int lag = minLag; lag <= maxLag; lag++)
                {
                    double sum = 0;
                    for (int f = 0; f + lag < frames; f++) sum += onset[f] * onset[f + lag];
                    corr[lag] = sum / (frames - lag);
                }
                int bestLag = minLag; double bestCorr = -1e9;
                for (int lag = minLag; lag <= maxLag; lag++)
                {
                    // gentle prior favouring 60-180 BPM
                    double bpm = 6000.0 / lag;
                    double prior = Math.Exp(-Math.Pow(Math.Log(bpm / 110.0), 2) / 1.2);
                    double v = corr[lag] * (0.55 + 0.45 * prior);
                    if (v > bestCorr) { bestCorr = v; bestLag = lag; }
                }
                // parabolic interpolation for sub-frame precision
                double shift = 0;
                if (bestLag > minLag && bestLag < maxLag)
                {
                    double a = corr[bestLag - 1], b = corr[bestLag], c = corr[bestLag + 1];
                    double denom = a - 2 * b + c;
                    if (Math.Abs(denom) > 1e-12) shift = 0.5 * (a - c) / denom;
                }
                mp3Bpm = 6000.0 / (bestLag + shift);
            }

            double scoreBpm = score.BpmEstimate();
            double diffPct = scoreBpm > 0 && mp3Bpm > 0
                ? Math.Abs(mp3Bpm - scoreBpm) / scoreBpm * 100 : 999;
            // also accept exact double/half tempo as the same pulse
            double diffPctFolded = Math.Min(diffPct,
                Math.Min(Math.Abs(mp3Bpm * 2 - scoreBpm), Math.Abs(mp3Bpm / 2 - scoreBpm))
                / scoreBpm * 100);
            string verdict = diffPctFolded < 2 ? "一致"
                : diffPctFolded < 5 ? "接近"
                : "不一致";
            double ratio = scoreBpm > 0 ? mp3Bpm / scoreBpm : 0;
            string relation;
            if (diffPct < 5)
                relation = "MP3 和你的谱子速度基本相同";
            else if (Math.Abs(ratio - 2) / 2 * 100 < 5)
                relation = "MP3 是你谱子的 2 倍速，你每两拍敲一下";
            else if (Math.Abs(ratio - 0.5) / 0.5 * 100 < 5)
                relation = "MP3 是你谱子的一半速度，你每拍敲两下";
            else
                relation = "速度对不上，也不是整倍/整半";
            return new CompareResult
            {
                FileName = Path.GetFileName(path),
                ScoreBpm = scoreBpm,
                Mp3Bpm = mp3Bpm,
                Ratio = ratio,
                FoldedDiffPct = diffPctFolded,
                Verdict = verdict,
                Relation = relation
            };
        }
    }

    // Staff panel that can actually take keyboard focus (a plain Panel
    // cannot, which is why focus used to stay on the buttons).
    class CanvasPanel : Panel
    {
        public CanvasPanel()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            TabStop = true;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Space || keyData == Keys.F
                || keyData == Keys.J || keyData == Keys.K)
                return true;
            return base.IsInputKey(keyData);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
