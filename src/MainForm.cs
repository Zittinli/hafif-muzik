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
[assembly: AssemblyVersion("2.0.0.0")]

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
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = g.DpiX / 96f;
                Application.Run(new MainForm());
            }
        }
    }

    sealed class MainForm : Form
    {
        readonly string dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HafifMuzik");
        readonly Components components;

        readonly Panel top = new Panel(), bottom = new Panel(), searchFrame = new Panel(), setup = new Panel();
        readonly TextBox search = new TextBox();
        readonly FlatButton go = new FlatButton("Ara", Glyph.Search);
        readonly FlatButton tabResults = new FlatButton("Arama", Glyph.None);
        readonly FlatButton tabSaved = new FlatButton("İndirilenler", Glyph.None);
        readonly FlatButton menuButton = new FlatButton("Menü", Glyph.Menu);
        readonly TrackList list = new TrackList();
        readonly SavedList saved = new SavedList();
        readonly Label notice = new Label();
        readonly Label status = new Label(), credit = new CreditLabel();
        readonly Slider progress = new Slider("İndirme ilerlemesi");
        readonly FlatButton download = new FlatButton("İndir", Glyph.None);
        readonly FlatButton open = new FlatButton("Dosyayı aç", Glyph.None);
        readonly Label setupTitle = new Label(), setupText = new Label();
        readonly FlatButton setupButton = new FlatButton("Kur", Glyph.None);
        readonly Slider setupProgress = new Slider("Kurulum ilerlemesi");
        readonly ToolStripMenuItem updateItem = new ToolStripMenuItem("YouTube desteğini güncelle");
        readonly ToolTip tips = new ToolTip();
        readonly List<FlatButton> formats = new List<FlatButton>();
        readonly System.Windows.Forms.Timer ramTimer = new System.Windows.Forms.Timer();
        readonly Label memory = new Label();

        List<Track> results = new List<Track>();
        List<SavedFile> files = new List<SavedFile>();
        Query query;
        DownloadJob job;
        bool showSaved;
        string format = "mp3";
        string resultsNotice = "Şarkı adı yaz ya da YouTube bağlantısı yapıştır.\nSeçtiğin kayıt varsayılan olarak MP3 iner.";

        public MainForm()
        {
            components = new Components(dataDir);

            AutoScaleMode = AutoScaleMode.None;
            Text = "Hafif Müzik";
            Font = Theme.Body;
            BackColor = Theme.Back;
            ForeColor = Theme.Ink;
            ClientSize = new Size(Theme.S(480), Theme.S(700));
            MinimumSize = new Size(Theme.S(400), Theme.S(520));
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (ArgumentException) { }

            BuildTop();
            BuildBottom();
            BuildSetup();

            notice.ForeColor = Theme.Muted;
            notice.TextAlign = ContentAlignment.MiddleCenter;
            notice.UseMnemonic = false;
            list.Activated += delegate(int i) { StartDownload(results[i]); };
            saved.Activated += delegate(int i) { OpenFile(files[i].Path); };
            Controls.AddRange(new Control[] { setup, notice, list, saved, top, bottom });

            ramTimer.Interval = 2000;
            ramTimer.Tick += delegate
            {
                if (WindowState != FormWindowState.Minimized)
                    memory.Text = "RAM: " + Memory.OfSelf() / (1024 * 1024) + " MB";
            };
            ramTimer.Start();

            ShowTab(false);
            setup.Visible = !components.Ready;
            search.Enabled = go.Enabled = updateItem.Enabled = components.Ready;
            if (components.Ready)
            {
                RefreshSaved();
                AddShortcut(false);
            }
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
            tabSaved.Text = "İndirilenler";
            tabResults.Font = tabSaved.Font = Theme.Strong;
            tabResults.Click += delegate { ShowTab(false); };
            tabSaved.Click += delegate { ShowTab(true); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors());
            menu.ShowImageMargin = false;
            ToolStripMenuItem shortcut = new ToolStripMenuItem("Masaüstüne kısayol ekle");
            shortcut.Click += delegate { AddShortcut(true); };
            ToolStripMenuItem folder = new ToolStripMenuItem("İndirilenler klasörünü aç");
            folder.Click += delegate { OpenFolder(); };
            updateItem.Click += delegate { UpdateYouTubeSupport(); };
            menu.Items.AddRange(new ToolStripItem[] { shortcut, folder, updateItem });
            foreach (ToolStripItem item in menu.Items) item.ForeColor = Theme.Ink;
            menuButton.Click += delegate { menu.Show(menuButton, new Point(menuButton.Width - menu.PreferredSize.Width, menuButton.Height)); };

            top.Controls.AddRange(new Control[] { searchFrame, go, tabResults, tabSaved, menuButton });
            top.Layout += delegate
            {
                int m = Theme.S(14), h = Theme.S(42);
                go.SetBounds(top.Width - m - h, m, h, h);
                searchFrame.SetBounds(m, m, go.Left - m - Theme.S(6), h);
                search.SetBounds(Theme.S(14), (h - search.Height) / 2, searchFrame.Width - Theme.S(28), search.Height);
                int y = m + h + Theme.S(8), th = Theme.S(32);
                tabResults.SetBounds(m, y, Theme.S(80), th);
                tabSaved.SetBounds(tabResults.Right + Theme.S(4), y, Theme.S(118), th);
                menuButton.SetBounds(top.Width - m - Theme.S(36), y, Theme.S(36), th);
            };
        }

        void BuildBottom()
        {
            bottom.BackColor = Theme.Panel;
            status.ForeColor = Theme.Muted;
            status.Font = Theme.Small;
            status.AutoEllipsis = true;
            status.UseMnemonic = false;
            status.Text = "Biçim: MP3";
            memory.ForeColor = Theme.Muted;
            memory.Font = Theme.Small;
            memory.TextAlign = ContentAlignment.MiddleRight;
            tips.SetToolTip(memory, "Uygulamanın kullandığı RAM");

            foreach (string name in Formats.All)
            {
                FlatButton chip = new FlatButton(name.ToUpperInvariant(), Glyph.None);
                chip.Text = name.ToUpperInvariant();
                chip.Font = Theme.Small;
                chip.Tag = name;
                chip.Click += delegate(object sender, EventArgs e)
                {
                    format = (string)((FlatButton)sender).Tag;
                    PaintFormats();
                    status.Text = "Biçim: " + format.ToUpperInvariant();
                };
                formats.Add(chip);
                bottom.Controls.Add(chip);
            }
            PaintFormats();

            progress.ReadOnly = true;
            progress.Enabled = true;
            download.Text = "İndir";
            download.Font = Theme.Strong;
            download.Filled = true;
            download.Click += delegate { DownloadSelected(); };
            open.Text = "Dosyayı aç";
            open.Font = Theme.Strong;
            open.Click += delegate { OpenSelected(); };
            tips.SetToolTip(download, "Seçili kaydı indir");
            tips.SetToolTip(open, "Seçili dosyayı aç");

            bottom.Controls.AddRange(new Control[] { status, progress, download, open, credit, memory });
            bottom.Layout += delegate
            {
                int m = Theme.S(14), w = bottom.Width;
                int chipW = Math.Max(Theme.S(36), (w - m * 2 - Theme.S(4) * (formats.Count - 1)) / formats.Count), chipH = Theme.S(28), x = m, y = Theme.S(10);
                foreach (FlatButton chip in formats)
                {
                    chip.SetBounds(x, y, chipW, chipH);
                    x += chipW + Theme.S(4);
                }
                status.SetBounds(m, Theme.S(44), w - m * 2 - Theme.S(90), Theme.S(20));
                memory.SetBounds(w - m - Theme.S(90), Theme.S(44), Theme.S(90), Theme.S(20));
                progress.SetBounds(m, Theme.S(66), w - m * 2, Theme.S(18));
                int bh = Theme.S(40), by = Theme.S(92);
                download.SetBounds(m, by, Theme.S(120), bh);
                open.SetBounds(download.Right + Theme.S(8), by, Theme.S(130), bh);
                credit.SetBounds(m, Theme.S(142), Theme.S(180), Theme.S(20));
            };
        }

        void PaintFormats()
        {
            foreach (FlatButton chip in formats)
            {
                chip.Selected = (string)chip.Tag == format;
                chip.Invalidate();
            }
        }

        void BuildSetup()
        {
            setup.BackColor = Theme.Back;
            setupTitle.Font = Theme.Heading;
            setupTitle.Text = "Bir kerelik kurulum";
            setupText.ForeColor = Theme.Muted;
            setupText.Text = "İndirmek için üç yardımcı program gerekiyor. Resmi sayfalarından indirilip doğrulanacaklar.\n\n"
                + "Yaklaşık 190 MB iner. yt-dlp bilgisayarında olmasa da kurulum bunu kendisi yapar.";
            setupButton.Text = "İndir ve kur";
            setupButton.Font = Theme.Strong;
            setupButton.Filled = true;
            setupButton.Click += delegate { RunSetup(); };
            setupProgress.ReadOnly = true;
            setupProgress.Visible = false;
            setup.Controls.AddRange(new Control[] { setupTitle, setupText, setupProgress, setupButton });
            setup.Layout += delegate
            {
                int w = Math.Min(Theme.S(360), setup.Width - Theme.S(48)), x = (setup.Width - w) / 2;
                int y = Math.Max(Theme.S(12), (setup.Height - Theme.S(270)) / 2);
                setupTitle.SetBounds(x, y, w, Theme.S(34));
                setupText.SetBounds(x, y + Theme.S(42), w, Theme.S(150));
                setupProgress.SetBounds(x - Theme.S(6), y + Theme.S(198), w + Theme.S(12), Theme.S(20));
                setupButton.SetBounds(x, y + Theme.S(226), Theme.S(140), Theme.S(42));
            };
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int w = ClientSize.Width, h = ClientSize.Height, th = Theme.S(106), bh = Theme.S(168);
            top.SetBounds(0, 0, w, th);
            bottom.SetBounds(0, h - bh, w, bh);
            Rectangle middle = new Rectangle(0, th, w, Math.Max(0, h - th - bh));
            list.Bounds = middle;
            saved.Bounds = middle;
            setup.Bounds = middle;
            notice.Bounds = Rectangle.Inflate(middle, -Theme.S(32), -Theme.S(16));
        }

        void Post(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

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
                RefreshSaved();
                search.Focus();
            });
        }

        void UpdateYouTubeSupport()
        {
            updateItem.Enabled = false;
            status.Text = "YouTube desteği güncelleniyor...";
            InBackground(delegate { components.InstallYtDlp(delegate { }); }, delegate(string error)
            {
                updateItem.Enabled = true;
                status.Text = error == null ? "YouTube desteği güncellendi." : "Güncellenemedi. Biraz sonra tekrar dene.";
            });
        }

        void InBackground(Action work, Action<string> done)
        {
            Thread t = new Thread(delegate()
            {
                string error = null;
                try { work(); }
                catch (Exception ex) { error = ex.Message; }
                GC.Collect();
                Post(delegate { done(error); });
            });
            t.IsBackground = true;
            t.Start();
        }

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
                    if (!showSaved) ShowTab(false);
                });
            });
        }

        void ShowTab(bool savedTab)
        {
            showSaved = savedTab;
            tabResults.Selected = !savedTab;
            tabSaved.Selected = savedTab;
            tabResults.Invalidate();
            tabSaved.Invalidate();
            if (savedTab) RefreshSaved();

            list.Visible = !savedTab && results.Count > 0;
            saved.Visible = savedTab && files.Count > 0;
            notice.Visible = savedTab ? files.Count == 0 : results.Count == 0;
            if (savedTab)
            {
                saved.BeginUpdate();
                saved.Items.Clear();
                saved.Items.AddRange(files.ToArray());
                saved.EndUpdate();
                notice.Text = "Henüz indirilmiş bir şey yok.\nAramadan bir kayıt seçip İndir'e bas.";
            }
            else
            {
                list.BeginUpdate();
                list.Items.Clear();
                list.Items.AddRange(results.ToArray());
                list.EndUpdate();
                notice.Text = resultsNotice;
            }
            open.Enabled = savedTab && files.Count > 0;
            download.Enabled = !savedTab && results.Count > 0 && job == null;
        }

        void RefreshSaved()
        {
            try { files = SavedFile.List(components.Folder); }
            catch (IOException) { files = new List<SavedFile>(); }
        }

        void DownloadSelected()
        {
            if (showSaved || list.SelectedIndex < 0 || list.SelectedIndex >= results.Count)
            {
                status.Text = "Önce listeden bir kayıt seç.";
                return;
            }
            StartDownload(results[list.SelectedIndex]);
        }

        void StartDownload(Track track)
        {
            if (job != null || !components.Ready) return;
            download.Enabled = false;
            progress.Value = 0;
            status.Text = track.Title;
            string chosen = format;
            job = DownloadJob.Start(components, track, chosen,
                delegate(double part, string step)
                {
                    Post(delegate
                    {
                        progress.Value = part;
                        status.Text = step + " · " + track.Title;
                    });
                },
                delegate(string path, string error)
                {
                    Post(delegate
                    {
                        job = null;
                        download.Enabled = !showSaved && results.Count > 0;
                        if (error != null)
                        {
                            progress.Value = 0;
                            status.Text = TextUtil.FriendlyError(error);
                            tips.SetToolTip(status, status.Text);
                            return;
                        }
                        progress.Value = 1;
                        status.Text = "İndi: " + Path.GetFileName(path);
                        tips.SetToolTip(status, path);
                        RefreshSaved();
                        if (showSaved) ShowTab(true);
                    });
                });
        }

        void OpenSelected()
        {
            if (!showSaved) { ShowTab(true); return; }
            if (saved.SelectedIndex < 0 || saved.SelectedIndex >= files.Count)
            {
                status.Text = "Önce indirilenlerden birini seç.";
                return;
            }
            OpenFile(files[saved.SelectedIndex].Path);
        }

        void OpenFile(string path)
        {
            if (!File.Exists(path))
            {
                status.Text = "Dosya yerinde yok. Listeyi yenilemek için İndirilenler'e tekrar bas.";
                RefreshSaved();
                if (showSaved) ShowTab(true);
                return;
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        void OpenFolder()
        {
            Directory.CreateDirectory(components.Folder);
            Process.Start("explorer.exe", TextUtil.QuoteArg(components.Folder));
        }

        void AddShortcut(bool requested)
        {
            try
            {
                bool created = requested;
                if (requested) Shortcut.Create(dataDir, Application.ExecutablePath);
                else created = Shortcut.Install(dataDir, Application.ExecutablePath);
                if (created) status.Text = "Masaüstüne \"Hafif Müzik\" kısayolu eklendi.";
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is COMException)) throw;
                status.Text = "Kısayol eklenemedi: " + ex.Message;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.F)) { search.Focus(); search.SelectAll(); return true; }
            if (keyData == (Keys.Control | Keys.A) && search.Focused) { search.SelectAll(); return true; }
            if (keyData == Keys.Enter && list.Focused && list.SelectedIndex >= 0)
            {
                StartDownload(results[list.SelectedIndex]);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            ramTimer.Stop();
            if (query != null) query.Cancel();
            if (job != null) job.Cancel();
            base.OnFormClosed(e);
        }
    }

    /// <summary>İndirilen dosyaların listesi. Çift tıklamak ya da Enter dosyayı açar.</summary>
    sealed class SavedList : ListBox
    {
        int hoverIndex = -1;
        Bitmap row;
        public event Action<int> Activated;

        public SavedList()
        {
            AccessibleName = "İndirilenler";
            DrawMode = DrawMode.OwnerDrawFixed;
            BorderStyle = BorderStyle.None;
            IntegralHeight = false;
            ItemHeight = Theme.S(54);
            BackColor = Theme.Back;
            ForeColor = Theme.Ink;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkScrollbars(this);
        }

        int RowAt(Point p)
        {
            int i = Items.Count == 0 ? -1 : IndexFromPoint(p);
            return i >= 0 && i < Items.Count && GetItemRectangle(i).Contains(p) ? i : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = RowAt(e.Location);
            if (i != hoverIndex)
            {
                hoverIndex = i;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hoverIndex = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            int i = RowAt(e.Location);
            if (i >= 0 && Activated != null) Activated(i);
            base.OnMouseDoubleClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && SelectedIndex >= 0 && Activated != null)
            {
                Activated(SelectedIndex);
                e.Handled = e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count || e.Bounds.Width <= 0) return;
            SavedFile file = (SavedFile)Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            if (row == null || row.Size != e.Bounds.Size)
            {
                if (row != null) row.Dispose();
                row = new Bitmap(e.Bounds.Width, e.Bounds.Height);
            }
            using (Graphics g = Graphics.FromImage(row))
            {
                Rectangle b = new Rectangle(Point.Empty, row.Size);
                using (SolidBrush back = new SolidBrush(selected ? Theme.Raised : e.Index == hoverIndex ? Theme.Panel : Theme.Back))
                    g.FillRectangle(back, b);
                int left = Theme.S(16);
                int meta = Theme.S(92);
                const TextFormatFlags Flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
                TextRenderer.DrawText(g, file.Name, Theme.Strong, new Rectangle(left, Theme.S(7), b.Width - left - meta, Theme.S(22)), Theme.Ink, Flags);
                TextRenderer.DrawText(g, file.Format.ToUpperInvariant() + "  ·  " + TextUtil.Size(file.Bytes), Theme.Small,
                    new Rectangle(left, Theme.S(28), b.Width - left - meta, Theme.S(18)), Theme.Muted, Flags);
                TextRenderer.DrawText(g, "Aç", Theme.Small, new Rectangle(b.Width - meta, 0, meta - Theme.S(12), b.Height),
                    selected ? Theme.Accent : Theme.Muted, Flags | TextFormatFlags.Right);
            }
            e.Graphics.DrawImageUnscaled(row, e.Bounds.Location);
        }
    }

    sealed class CreditLabel : Label
    {
        public CreditLabel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            AccessibleName = "made by posni";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            Font font = Theme.Small;
            const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics, "made by", font, new Point(0, 2), Color.White, Flags);
            int w = TextRenderer.MeasureText(e.Graphics, "made by", font, Size.Empty, Flags).Width;
            TextRenderer.DrawText(e.Graphics, "posni", font, new Point(w + Theme.S(5), 2), Theme.Accent, Flags);
        }
    }
}
