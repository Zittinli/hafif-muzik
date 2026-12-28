using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Hafif Müzik")]
[assembly: AssemblyProduct("Hafif Müzik")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace HafifMuzik
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool first;
            using (new Mutex(true, "HafifMuzik-tek-pencere", out first))
            {
                if (!first)
                {
                    MessageBox.Show("Hafif Müzik zaten açık. Görev çubuğuna bak.", "Hafif Müzik");
                    return;
                }
                // Eski .NET sürümleri TLS 1.2'yi kendiliğinden açmaz, GitHub ise onu şart koşar.
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = g.DpiX / 96f;
                Application.Run(new MainForm());
            }
        }
    }

    sealed class MainForm : Form
    {
        const int WmHotkey = 0x0312;
        const int KeyNext = 0xB0, KeyPrevious = 0xB1, KeyPlayPause = 0xB3;
        const int MaxSkips = 3;

        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr window, int id);

        readonly string dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HafifMuzik");
        readonly Store store;
        readonly Components components;
        readonly Player player;
        readonly Random random = new Random();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

        readonly Panel top = new Panel(), bottom = new Panel(), searchFrame = new Panel(), setup = new Panel();
        readonly TextBox search = new TextBox();
        readonly FlatButton go = new FlatButton("Ara", Glyph.Search);
        readonly FlatButton tabResults = new FlatButton("Arama", Glyph.None);
        readonly FlatButton tabFavorites = new FlatButton("Favoriler", Glyph.None);
        readonly FlatButton menuButton = new FlatButton("Menü", Glyph.Menu);
        readonly TrackList list = new TrackList();
        readonly Label notice = new Label();
        readonly Label nowTitle = new Label(), nowChannel = new Label(), elapsed = new Label(), total = new Label(), memory = new Label();
        readonly Slider seek = new Slider("Şarkının konumu"), volume = new Slider("Ses");
        readonly FlatButton shuffle = new FlatButton("Karışık çal", Glyph.Shuffle);
        readonly FlatButton previous = new FlatButton("Önceki", Glyph.Previous);
        readonly FlatButton play = new FlatButton("Çal", Glyph.Play);
        readonly FlatButton next = new FlatButton("Sonraki", Glyph.Next);
        readonly FlatButton heart = new FlatButton("Favorilere ekle", Glyph.Heart);
        readonly PictureBox volumeIcon = new PictureBox();
        readonly Label setupTitle = new Label(), setupText = new Label();
        readonly FlatButton setupButton = new FlatButton("Kur", Glyph.None);
        readonly Slider setupProgress = new Slider("Kurulum ilerlemesi");
        readonly ToolStripMenuItem updateItem = new ToolStripMenuItem("YouTube desteğini güncelle");
        readonly ToolTip tips = new ToolTip();

        List<Track> results = new List<Track>();
        List<Track> queue = new List<Track>();
        readonly Stack<Track> history = new Stack<Track>();
        Track current;
        Query query;
        bool showFavorites;
        bool shuffling;
        bool startedAutomatically;
        int skips;
        int ticks;
        string statusText;
        string resultsNotice = "Bir şarkı ya da sanatçı ara.\nYouTube veya YouTube Music liste bağlantısı da yapıştırabilirsin.";

        public MainForm()
        {
            store = new Store(dataDir);
            components = new Components(dataDir);
            player = new Player(components, Post);

            AutoScaleMode = AutoScaleMode.None;
            Text = "Hafif Müzik";
            Font = Theme.Body;
            BackColor = Theme.Back;
            ForeColor = Theme.Ink;
            ClientSize = new Size(Theme.S(460), Theme.S(660));
            MinimumSize = new Size(Theme.S(380), Theme.S(480));
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            BuildTop();
            BuildBottom();
            BuildSetup();

            notice.ForeColor = Theme.Muted;
            notice.TextAlign = ContentAlignment.MiddleCenter;
            notice.UseMnemonic = false;
            list.IsFavorite = store.IsFavorite;
            list.Activated += delegate(int i)
            {
                queue = new List<Track>(showFavorites ? store.Favorites : results);
                Start(queue[i], false);
            };
            list.HeartClicked += ToggleFavorite;
            Controls.AddRange(new Control[] { setup, notice, list, top, bottom });

            player.Changed += RefreshPlayer;
            player.Finished += delegate { Advance(true); };
            player.Failed += OnFailed;

            timer.Interval = 500;
            timer.Tick += OnTick;
            timer.Start();

            ShowTab(false);
            RefreshPlayer();
            setup.Visible = !components.Ready;
            search.Enabled = go.Enabled = updateItem.Enabled = components.Ready;
            if (components.Ready) AddShortcut(false);
        }

        void BuildTop()
        {
            top.BackColor = Theme.Back;
            searchFrame.BackColor = Theme.Back;
            searchFrame.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath p = Theme.Round(new RectangleF(1, 1, searchFrame.Width - 3, searchFrame.Height - 3), Theme.S(10)))
                using (SolidBrush b = new SolidBrush(Theme.Panel))
                using (Pen pen = new Pen(search.Focused ? Theme.Accent : Theme.Raised, Theme.S(1.5f)))
                {
                    e.Graphics.FillPath(b, p);
                    e.Graphics.DrawPath(pen, p);
                }
            };
            searchFrame.Resize += delegate { searchFrame.Invalidate(); };
            searchFrame.MouseDown += delegate { search.Focus(); };
            search.BorderStyle = BorderStyle.None;
            search.BackColor = Theme.Panel;
            search.ForeColor = Theme.Ink;
            search.Font = new Font("Segoe UI", 11f);
            search.AccessibleName = "Şarkı ara ya da bağlantı yapıştır";
            search.GotFocus += delegate { searchFrame.Invalidate(); };
            search.LostFocus += delegate { searchFrame.Invalidate(); };
            search.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.Handled = e.SuppressKeyPress = true;
                Search();
            };
            go.Click += delegate { Search(); };
            searchFrame.Controls.Add(search);

            tabResults.Text = "Arama";
            tabFavorites.Text = "Favoriler";
            tabResults.Font = tabFavorites.Font = Theme.Strong;
            tabResults.Click += delegate { ShowTab(false); };
            tabFavorites.Click += delegate { ShowTab(true); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors());
            menu.ShowImageMargin = false;
            updateItem.Click += delegate { UpdateYouTubeSupport(); };
            ToolStripMenuItem folder = new ToolStripMenuItem("Uygulama klasörünü aç");
            folder.Click += delegate { Process.Start("explorer.exe", TextUtil.QuoteArg(dataDir)); };
            ToolStripMenuItem shortcut = new ToolStripMenuItem("Masaüstüne kısayol ekle");
            shortcut.Click += delegate { AddShortcut(true); };
            menu.Items.AddRange(new ToolStripItem[] { shortcut, updateItem, folder });
            foreach (ToolStripItem item in menu.Items) item.ForeColor = Theme.Ink;
            menuButton.Click += delegate { menu.Show(menuButton, new Point(menuButton.Width - menu.PreferredSize.Width, menuButton.Height)); };

            top.Controls.AddRange(new Control[] { searchFrame, go, tabResults, tabFavorites, menuButton });
            top.Layout += delegate
            {
                int m = Theme.S(14), h = Theme.S(42);
                go.SetBounds(top.Width - m - h, m, h, h);
                searchFrame.SetBounds(m, m, go.Left - m - Theme.S(6), h);
                search.SetBounds(Theme.S(14), (h - search.Height) / 2, searchFrame.Width - Theme.S(28), search.Height);
                int y = m + h + Theme.S(8), th = Theme.S(32);
                tabResults.SetBounds(m, y, Theme.S(80), th);
                tabFavorites.SetBounds(tabResults.Right + Theme.S(4), y, Theme.S(96), th);
                menuButton.SetBounds(top.Width - m - Theme.S(36), y, Theme.S(36), th);
            };
        }

        void BuildBottom()
        {
            bottom.BackColor = Theme.Panel;
            foreach (Label l in new[] { nowTitle, nowChannel, elapsed, total, memory })
            {
                l.AutoSize = false;
                l.UseMnemonic = false;
                l.AutoEllipsis = true;
                l.ForeColor = Theme.Muted;
                l.Font = Theme.Small;
            }
            nowTitle.Font = Theme.Strong;
            nowTitle.ForeColor = Theme.Ink;
            total.TextAlign = memory.TextAlign = ContentAlignment.MiddleRight;
            nowTitle.TextAlign = nowChannel.TextAlign = elapsed.TextAlign = ContentAlignment.MiddleLeft;
            tips.SetToolTip(memory, "Uygulama ile oynatıcının birlikte kullandığı RAM");

            play.Filled = true;
            shuffle.Click += delegate
            {
                shuffling = !shuffling;
                shuffle.Selected = shuffling;
                shuffle.Invalidate();
            };
            previous.Click += delegate { GoBack(); };
            next.Click += delegate { Advance(false); };
            play.Click += delegate { TogglePlay(); };
            heart.Click += delegate { if (current != null) ToggleFavorite(current); };
            foreach (FlatButton b in new[] { shuffle, previous, play, next, heart, go, menuButton }) tips.SetToolTip(b, b.AccessibleName);

            seek.Dragged += delegate(double v) { elapsed.Text = TextUtil.Duration(v * player.Duration); };
            seek.Committed += delegate(double v) { player.Seek(v * player.Duration); };
            volume.Value = store.Volume / 100.0;
            volume.Dragged += delegate(double v)
            {
                store.Volume = (int)Math.Round(v * 100);
                player.SetVolume(store.Volume);
            };
            volumeIcon.Paint += delegate(object s, PaintEventArgs e)
            {
                Icons.Draw(e.Graphics, Glyph.Volume, new RectangleF(0, 0, volumeIcon.Width, volumeIcon.Height), Theme.Muted);
            };

            bottom.Controls.AddRange(new Control[]
            {
                nowTitle, nowChannel, heart, elapsed, seek, total, shuffle, previous, play, next, volumeIcon, volume, memory
            });
            bottom.Layout += delegate
            {
                int m = Theme.S(16), w = bottom.Width, hs = Theme.S(36);
                heart.SetBounds(w - m - hs, Theme.S(12), hs, hs);
                // Yükseklik yazı tipinden alınır; sabit değerler Segoe UI'da ş, ç ve y'nin altını kesiyordu.
                nowTitle.SetBounds(m, Theme.S(8), heart.Left - m - Theme.S(8), nowTitle.Font.Height + Theme.S(5));
                nowChannel.SetBounds(m, nowTitle.Bottom, nowTitle.Width, nowChannel.Font.Height + Theme.S(6));
                int y = Theme.S(58), tw = Theme.S(46), sh = Theme.S(20);
                elapsed.SetBounds(m, y, tw, sh);
                total.SetBounds(w - m - tw, y, tw, sh);
                seek.SetBounds(elapsed.Right, y, total.Left - elapsed.Right, sh);

                int big = Theme.S(48), small = Theme.S(38), cy = Theme.S(108);
                shuffle.SetBounds(m - Theme.S(8), cy - small / 2, small, small);
                previous.SetBounds(shuffle.Right + Theme.S(6), cy - small / 2, small, small);
                play.SetBounds(previous.Right + Theme.S(6), cy - big / 2, big, big);
                next.SetBounds(play.Right + Theme.S(6), cy - small / 2, small, small);
                int vx = next.Right + Theme.S(18), icon = Theme.S(18);
                volumeIcon.SetBounds(vx, cy - icon / 2, icon, icon);
                volume.SetBounds(volumeIcon.Right + Theme.S(4), cy - sh / 2, w - m - volumeIcon.Right - Theme.S(4), sh);
                memory.SetBounds(w - m - Theme.S(150), Theme.S(136), Theme.S(150), Theme.S(18));
            };
        }

        void BuildSetup()
        {
            setup.BackColor = Theme.Back;
            setupTitle.Font = Theme.Heading;
            setupTitle.Text = "Bir kerelik kurulum";
            setupText.ForeColor = Theme.Muted;
            setupText.Text = "Müziği çalmak için üç küçük yardımcı program gerekiyor: mpv, yt-dlp ve deno. "
                + "Resmi sayfalarından indirilip doğrulanacaklar.\n\nYaklaşık 130 MB iner, diskte 300 MB kadar yer kaplar.";
            setupButton.Text = "İndir ve kur";
            setupButton.Font = Theme.Strong;
            setupButton.Filled = true;
            setupButton.Click += delegate { RunSetup(); };
            setupProgress.ReadOnly = true;
            setupProgress.Visible = false;
            setup.Controls.AddRange(new Control[] { setupTitle, setupText, setupProgress, setupButton });
            setup.Layout += delegate
            {
                int w = Math.Min(Theme.S(340), setup.Width - Theme.S(48)), x = (setup.Width - w) / 2;
                int y = Math.Max(Theme.S(12), (setup.Height - Theme.S(270)) / 2);
                setupTitle.SetBounds(x, y, w, Theme.S(34));
                setupText.SetBounds(x, y + Theme.S(42), w, Theme.S(140));
                setupProgress.SetBounds(x - Theme.S(6), y + Theme.S(188), w + Theme.S(12), Theme.S(20));
                setupButton.SetBounds(x, y + Theme.S(216), Theme.S(140), Theme.S(42));
            };
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int w = ClientSize.Width, h = ClientSize.Height, th = Theme.S(106), bh = Theme.S(162);
            top.SetBounds(0, 0, w, th);
            bottom.SetBounds(0, h - bh, w, bh);
            Rectangle middle = new Rectangle(0, th, w, Math.Max(0, h - th - bh));
            list.Bounds = middle;
            setup.Bounds = middle;
            notice.Bounds = Rectangle.Inflate(middle, -Theme.S(32), -Theme.S(16));
        }

        void Post(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        // ---- Kurulum ve güncelleme ----

        void RunSetup()
        {
            if (!Environment.Is64BitOperatingSystem)
            {
                setupText.Text = "Bu uygulama 64 bit Windows gerektiriyor.";
                return;
            }
            setupButton.Enabled = false;
            setupButton.Text = "Kuruluyor...";
            setupProgress.Value = 0;
            setupProgress.Visible = true;
            InBackground(delegate
            {
                int lastPercent = -1;
                components.Install(delegate(string step, double p)
                {
                    int percent = (int)(p * 100);
                    if (percent == lastPercent) return;
                    lastPercent = percent;
                    Post(delegate { setupText.Text = step + "\n%" + percent; setupProgress.Value = p; });
                });
            }, delegate(string error)
            {
                setupButton.Enabled = true;
                setupButton.Text = "Tekrar dene";
                setupProgress.Visible = false;
                if (error != null)
                {
                    setupText.Text = "Kurulum tamamlanamadı. İnternetini kontrol edip tekrar dene.\n\nAyrıntı: " + error;
                    return;
                }
                setup.Visible = false;
                AddShortcut(false);
                search.Enabled = go.Enabled = updateItem.Enabled = true;
                search.Focus();
            });
        }

        void AddShortcut(bool requested)
        {
            try
            {
                bool created = true;
                if (requested) Shortcut.Create(dataDir, Application.ExecutablePath);
                else created = Shortcut.Install(dataDir, Application.ExecutablePath);
                if (created) ShowStatus("Masaüstüne \"Hafif Müzik\" kısayolu eklendi.");
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is COMException)) throw;
                ShowStatus("Kısayol eklenemedi: " + ex.Message);
            }
        }

        void UpdateYouTubeSupport()
        {
            updateItem.Enabled = false;
            ShowStatus("YouTube desteği güncelleniyor...");
            InBackground(delegate { components.InstallYtDlp(delegate { }); }, delegate(string error)
            {
                updateItem.Enabled = true;
                ShowStatus(error == null ? "YouTube desteği güncellendi."
                    : "Güncellenemedi. Şarkı yüklenmiyorken tekrar dene.");
            });
        }

        void InBackground(Action work, Action<string> done)
        {
            Thread t = new Thread(delegate()
            {
                string error = null;
                try { work(); }
                catch (Exception ex) { error = ex.Message; }
                // İndirme ve arşiv açma tamponları, uygulama boştayken RAM'de kalmasın.
                GC.Collect();
                Post(delegate { done(error); });
            });
            t.IsBackground = true;
            t.Start();
        }

        // ---- Arama ve listeler ----

        void Search()
        {
            string text = search.Text.Trim();
            if (text.Length == 0 || !components.Ready) return;
            if (query != null) query.Cancel();
            results = new List<Track>();
            resultsNotice = "Aranıyor...";
            ShowTab(false);
            query = Query.Start(components, text, delegate(Query source, List<Track> found, string error)
            {
                Post(delegate
                {
                    if (source != query) return;
                    query = null;
                    results = found;
                    resultsNotice = error != null ? TextUtil.FriendlyError(error) : "Sonuç bulunamadı. Başka bir yazımla dene.";
                    if (!showFavorites) ShowTab(false);
                });
            });
        }

        void ShowTab(bool favorites)
        {
            showFavorites = favorites;
            tabResults.Selected = !favorites;
            tabFavorites.Selected = favorites;
            tabResults.Invalidate();
            tabFavorites.Invalidate();

            List<Track> tracks = favorites ? store.Favorites : results;
            list.BeginUpdate();
            list.Items.Clear();
            list.Items.AddRange(tracks.ToArray());
            list.EndUpdate();
            list.Visible = tracks.Count > 0;
            notice.Visible = tracks.Count == 0;
            notice.Text = favorites ? "Henüz favorin yok.\nBir şarkının yanındaki kalbe basınca burada görünür." : resultsNotice;
        }

        void ToggleFavorite(Track t)
        {
            try { store.ToggleFavorite(t); }
            catch (IOException ex) { MessageBox.Show(this, "Favoriler kaydedilemedi: " + ex.Message, Text); }
            if (showFavorites)
            {
                int topIndex = list.TopIndex;
                ShowTab(true);
                if (list.Items.Count > 0) list.TopIndex = Math.Min(topIndex, list.Items.Count - 1);
            }
            list.Invalidate();
            RefreshPlayer();
        }

        // ---- Çalma ----

        void Start(Track t, bool automatic)
        {
            if (current != null && current != t) history.Push(current);
            Begin(t, automatic);
        }

        void Begin(Track t, bool automatic)
        {
            current = t;
            startedAutomatically = automatic;
            if (!automatic) skips = 0;
            statusText = null;
            seek.Value = 0;
            list.PlayingId = t.Id;
            list.Invalidate();
            player.Play(t, store.Volume);
        }

        void TogglePlay()
        {
            if (player.Active) player.TogglePause();
            else if (current != null) Begin(current, false);
            else if (list.Visible && list.Items.Count > 0)
            {
                queue = new List<Track>(showFavorites ? store.Favorites : results);
                Start(queue[Math.Max(0, list.SelectedIndex)], false);
            }
        }

        void Advance(bool automatic)
        {
            if (queue.Count == 0) return;
            int i = queue.FindIndex(delegate(Track t) { return current != null && t.Id == current.Id; });
            if (shuffling && queue.Count > 1)
            {
                int pick = random.Next(queue.Count - 1);
                Start(queue[i >= 0 && pick >= i ? pick + 1 : pick], automatic);
            }
            else if (i + 1 < queue.Count) Start(queue[i + 1], automatic);
        }

        void GoBack()
        {
            if (player.Active && player.Position > 5) { player.Seek(0); seek.Value = 0; }
            else if (history.Count > 0) Begin(history.Pop(), false);
        }

        void OnFailed(string raw)
        {
            // Listedeki tek bozuk şarkı müziği durdurmasın; ama hepsi açılmıyorsa liste boşuna taranmasın.
            if (startedAutomatically && ++skips < MaxSkips) { Advance(true); return; }
            ShowStatus(TextUtil.FriendlyError(raw));
        }

        /// <summary>Mesaj, yeni bir şarkı başlayana kadar şarkı bilgisinin yerinde kalır.</summary>
        void ShowStatus(string text)
        {
            statusText = text;
            RefreshPlayer();
        }

        void RefreshPlayer()
        {
            bool playing = player.Active && !player.Paused;
            if (player.Active && !player.Loading) skips = 0;
            nowTitle.Text = current == null ? "Çalan bir şey yok" : current.Title;
            nowChannel.Text = statusText != null ? statusText : current == null ? "Listeden bir şarkıya çift tıkla" : player.Loading ? "Yükleniyor..." : current.Channel;
            tips.SetToolTip(nowChannel, statusText);
            Text = current != null && player.Active ? current.Title + " - Hafif Müzik" : "Hafif Müzik";

            play.Glyph = playing ? Glyph.Pause : Glyph.Play;
            play.AccessibleName = playing ? "Duraklat" : "Çal";
            tips.SetToolTip(play, play.AccessibleName);
            bool favorite = store.IsFavorite(current);
            heart.Glyph = favorite ? Glyph.HeartFull : Glyph.Heart;
            heart.Selected = favorite;
            heart.AccessibleName = favorite ? "Favorilerden çıkar" : "Favorilere ekle";
            tips.SetToolTip(heart, heart.AccessibleName);
            heart.Enabled = current != null;
            seek.Enabled = player.Active && !player.Loading;
            play.Invalidate();
            heart.Invalidate();
            seek.Invalidate();
            RefreshPosition();
        }

        void RefreshPosition()
        {
            total.Text = TextUtil.Duration(player.Duration);
            if (seek.Dragging) return;
            elapsed.Text = TextUtil.Duration(player.Position);
            seek.Value = player.Duration > 0 ? player.Position / player.Duration : 0;
        }

        void OnTick(object sender, EventArgs e)
        {
            if (WindowState == FormWindowState.Minimized) return;
            player.PollPosition();
            RefreshPosition();
            if (ticks++ % 4 != 0) return;
            memory.Text = "RAM: " + (Memory.OfSelf() + player.MemoryBytes) / (1024 * 1024) + " MB";
        }

        // ---- Klavye ve kapanış ----

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.F)) { search.Focus(); search.SelectAll(); return true; }
            if (keyData == (Keys.Control | Keys.A) && search.Focused) { search.SelectAll(); return true; }
            if (keyData == Keys.Space && list.Focused) { TogglePlay(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitleBar(this);
            foreach (int key in new[] { KeyNext, KeyPrevious, KeyPlayPause }) RegisterHotKey(Handle, key, 0, key);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmHotkey)
                switch (m.WParam.ToInt32())
                {
                    case KeyNext: Advance(false); break;
                    case KeyPrevious: GoBack(); break;
                    case KeyPlayPause: TogglePlay(); break;
                }
            base.WndProc(ref m);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            foreach (int key in new[] { KeyNext, KeyPrevious, KeyPlayPause }) UnregisterHotKey(Handle, key);
            if (query != null) query.Cancel();
            player.Dispose();
            try { store.SaveVolume(); } catch (IOException) { }
            base.OnFormClosed(e);
        }
    }
}
