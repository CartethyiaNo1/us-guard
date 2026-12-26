using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace USGuard
{
    public class MainForm : Form
    {
        private readonly GuardService _service;
        private bool _startHidden;
        private bool _forceShow;
        private bool _reallyExit;
        private bool _trayHintShown;
        private bool _trayReady;

        private Timer _timer;
        private NotifyIcon _tray;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _trayMasterItem;
        private ToolStripMenuItem _trayShowOnStartupItem;
        private ToolStripMenuItem _trayTestItem;

        private RoundedPanel _phasePill;
        private Label _phasePillText;
        private Label _phaseTitle;
        private Label _phaseDetail;
        private Label _ipValue;
        private Label _locValue;
        private Label _rttValue;
        private Label _latencyValue;
        private ComboBox _nodeCombo;
        private Button _proxyButton;

        private ToggleSwitch _masterToggle;
        private ToggleSwitch _systemToggle;
        private ToggleSwitch _testToggle;
        private Label _masterState;
        private Label _systemState;
        private Label _chromeState;
        private Label _extState;

        private Label _diagXray;
        private Label _diagTun;
        private Label _diagExt;
        private Label _footerNote;
        private Button _probeButton;
        private ListBox _logList;

        private string _lastLogSignature = "";
        private string _lastWindowTitle = "";
        private string _lastTrayText = "";
        private string _lastTrayPhase = "";
        private string _nodeSignature = "";
        private readonly List<string> _nodeIds = new List<string>();
        private bool _syncingNodes;
        private bool _startupBalloonShown;

        public MainForm(GuardService service, bool startHidden)
        {
            _service = service;
            _startHidden = startHidden;
            _forceShow = !startHidden;

            InitializeForm();
            BuildHeader();
            BuildHero();
            BuildSwitches();
            BuildFooter();
            BuildLogs();

            _timer = new Timer();
            _timer.Interval = 350;
            _timer.Tick += delegate { RefreshUi(); };
        }

        private void InitializeForm()
        {
            Text = "US Guard · 美国出口控制台";
            ClientSize = new Size(1000, 668);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = true;
            BackColor = UiTheme.Bg;
            ForeColor = UiTheme.Text;
            Font = UiTheme.Font(9f, FontStyle.Regular);
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            try { Icon = AppIcon.CreateIcon(32); } catch { }
            Shown += delegate
            {
                if (_startHidden) Hide();
            };
        }

        protected override void SetVisibleCore(bool value)
        {
            if (value && _startHidden && !_forceShow)
            {
                if (!IsHandleCreated) CreateHandle();
                return;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetupTray();
            if (_timer != null && !_timer.Enabled) _timer.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_reallyExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                if (!_trayHintShown && _trayReady)
                {
                    _trayHintShown = true;
                    try { _tray.ShowBalloonTip(2500, "US Guard 仍在运行", "窗口已收起到托盘。右键托盘图标选择“退出 US Guard”会停止代理并暂停守护。", ToolTipIcon.Info); }
                    catch { }
                }
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_timer != null) _timer.Stop();
            if (_tray != null)
            {
                try { _tray.Visible = false; _tray.Dispose(); } catch { }
                _tray = null;
            }
            base.OnFormClosed(e);
        }

        public void ShowMain()
        {
            _forceShow = true;
            _startHidden = false;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        private void ExitApplication()
        {
            _service.RequestExit();
            System.Threading.Thread.Sleep(1200);
            _reallyExit = true;
            if (_tray != null) { try { _tray.Visible = false; } catch { } }
            Close();
        }

        private RoundedPanel NewCard(int x, int y, int width, int height)
        {
            RoundedPanel p = new RoundedPanel();
            p.Location = new Point(x, y);
            p.Size = new Size(width, height);
            p.BackColor = UiTheme.Card;
            p.BorderColor = UiTheme.Border;
            p.Radius = 16;
            Controls.Add(p);
            return p;
        }

        private Label AddLabel(Control parent, string text, float size, FontStyle style, Color color, int x, int y, int w, int h)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = UiTheme.Font(size, style);
            l.ForeColor = color;
            l.BackColor = parent.BackColor;
            l.AutoSize = false;
            l.UseMnemonic = false;
            l.Location = new Point(x, y);
            l.Size = new Size(w, h);
            l.TextAlign = ContentAlignment.MiddleLeft;
            parent.Controls.Add(l);
            return l;
        }

        private void BuildHeader()
        {
            PictureBox logo = new PictureBox();
            logo.Image = AppIcon.CreateBitmap(42);
            logo.Size = new Size(42, 42);
            logo.Location = new Point(28, 15);
            logo.BackColor = UiTheme.Bg;
            logo.SizeMode = PictureBoxSizeMode.CenterImage;
            Controls.Add(logo);

            Label title = new Label();
            title.Text = "US GUARD";
            title.Font = UiTheme.Font(17f, FontStyle.Bold);
            title.ForeColor = UiTheme.Text;
            title.BackColor = UiTheme.Bg;
            title.AutoSize = false;
            title.Location = new Point(80, 10);
            title.Size = new Size(360, 27);
            title.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(title);

            Label sub = new Label();
            sub.Text = "美国出口 · 统一控制台";
            sub.Font = UiTheme.Font(9f, FontStyle.Regular);
            sub.ForeColor = UiTheme.Muted;
            sub.BackColor = UiTheme.Bg;
            sub.AutoSize = false;
            sub.Location = new Point(82, 37);
            sub.Size = new Size(360, 20);
            sub.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(sub);

            _phasePill = new RoundedPanel();
            _phasePill.Location = new Point(842, 21);
            _phasePill.Size = new Size(130, 30);
            _phasePill.Radius = 15;
            _phasePill.BackColor = UiTheme.Gray;
            _phasePill.BorderColor = UiTheme.Gray;
            Controls.Add(_phasePill);

            _phasePillText = new Label();
            _phasePillText.Dock = DockStyle.Fill;
            _phasePillText.Text = "正在启动";
            _phasePillText.Font = UiTheme.Font(9f, FontStyle.Bold);
            _phasePillText.ForeColor = Color.White;
            _phasePillText.BackColor = UiTheme.Gray;
            _phasePillText.TextAlign = ContentAlignment.MiddleCenter;
            _phasePillText.UseMnemonic = false;
            _phasePill.Controls.Add(_phasePillText);

            Label testLabel = new Label();
            testLabel.Text = "测试模式";
            testLabel.Font = UiTheme.Font(9f, FontStyle.Bold);
            testLabel.ForeColor = UiTheme.Muted;
            testLabel.BackColor = UiTheme.Bg;
            testLabel.AutoSize = false;
            testLabel.UseMnemonic = false;
            testLabel.Location = new Point(614, 21);
            testLabel.Size = new Size(112, 30);
            testLabel.TextAlign = ContentAlignment.MiddleRight;
            Controls.Add(testLabel);

            _testToggle = new ToggleSwitch();
            _testToggle.Location = new Point(734, 22);
            _testToggle.CheckedChanged += delegate
            {
                _service.SetTestMode(_testToggle.Checked);
                RefreshUi();
            };
            Controls.Add(_testToggle);
        }

        private void BuildHero()
        {
            RoundedPanel hero = NewCard(28, 76, 944, 134);
            _phaseTitle = AddLabel(hero, "正在启动…", 21f, FontStyle.Bold, UiTheme.Text, 24, 11, 650, 34);
            _phaseDetail = AddLabel(hero, "正在建立 Xray 与 USG-TUN 通道", 9.4f, FontStyle.Regular, UiTheme.Muted, 25, 46, 890, 22);

            AddLabel(hero, "出口 IP", 8f, FontStyle.Regular, UiTheme.Subtle, 24, 76, 180, 16);
            AddLabel(hero, "位置", 8f, FontStyle.Regular, UiTheme.Subtle, 214, 76, 200, 16);
            AddLabel(hero, "线路 RTT", 8f, FontStyle.Regular, UiTheme.Subtle, 430, 76, 100, 16);
            AddLabel(hero, "首连检测", 8f, FontStyle.Regular, UiTheme.Subtle, 542, 76, 116, 16);
            AddLabel(hero, "当前代理", 8f, FontStyle.Regular, UiTheme.Subtle, 660, 76, 240, 16);

            _ipValue = AddLabel(hero, "—", 13f, FontStyle.Bold, UiTheme.Text, 24, 91, 184, 27);
            _ipValue.Font = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Point);
            _locValue = AddLabel(hero, "—", 10.8f, FontStyle.Bold, UiTheme.Text, 214, 91, 208, 27);
            _rttValue = AddLabel(hero, "—", 12.5f, FontStyle.Bold, UiTheme.Text, 430, 91, 102, 27);
            _rttValue.Font = new Font("Segoe UI", 12.5f, FontStyle.Bold, GraphicsUnit.Point);
            _latencyValue = AddLabel(hero, "—", 12.5f, FontStyle.Bold, UiTheme.Text, 542, 91, 120, 27);
            _latencyValue.Font = new Font("Segoe UI", 12.5f, FontStyle.Bold, GraphicsUnit.Point);

            _nodeCombo = new ComboBox();
            _nodeCombo.Location = new Point(660, 89);
            _nodeCombo.Size = new Size(162, 28);
            _nodeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _nodeCombo.FlatStyle = FlatStyle.Flat;
            _nodeCombo.BackColor = Color.FromArgb(18, 34, 55);
            _nodeCombo.ForeColor = UiTheme.Text;
            _nodeCombo.Font = UiTheme.Font(9f, FontStyle.Bold);
            _nodeCombo.TabStop = false;
            _nodeCombo.SelectedIndexChanged += delegate
            {
                if (_syncingNodes) return;
                int idx = _nodeCombo.SelectedIndex;
                if (idx >= 0 && idx < _nodeIds.Count) _service.SelectProfile(_nodeIds[idx]);
            };
            hero.Controls.Add(_nodeCombo);

            _proxyButton = new Button();
            _proxyButton.Text = "自定义代理";
            _proxyButton.Font = UiTheme.Font(8.6f, FontStyle.Bold);
            _proxyButton.Location = new Point(828, 88);
            _proxyButton.Size = new Size(108, 29);
            _proxyButton.FlatStyle = FlatStyle.Flat;
            _proxyButton.FlatAppearance.BorderSize = 1;
            _proxyButton.FlatAppearance.BorderColor = Color.FromArgb(45, 70, 98);
            _proxyButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(26, 46, 72);
            _proxyButton.BackColor = Color.FromArgb(20, 35, 57);
            _proxyButton.ForeColor = UiTheme.Text;
            _proxyButton.Cursor = Cursors.Hand;
            _proxyButton.TabStop = false;
            _proxyButton.Click += delegate { OpenProxyDialog(); };
            hero.Controls.Add(_proxyButton);
        }

        private void BuildSwitches()
        {
            Label section = new Label();
            section.Text = "保护开关";
            section.Font = UiTheme.Font(9.5f, FontStyle.Bold);
            section.ForeColor = UiTheme.Muted;
            section.BackColor = UiTheme.Bg;
            section.AutoSize = false;
            section.Location = new Point(30, 219);
            section.Size = new Size(200, 20);
            section.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(section);

            Label hint = new Label();
            hint.Text = "TUN 总闸是唯一总开关 · Chrome 仅美国已强制锁定";
            hint.Font = UiTheme.Font(8.5f, FontStyle.Regular);
            hint.ForeColor = UiTheme.Subtle;
            hint.BackColor = UiTheme.Bg;
            hint.AutoSize = false;
            hint.Location = new Point(640, 219);
            hint.Size = new Size(332, 20);
            hint.TextAlign = ContentAlignment.MiddleRight;
            Controls.Add(hint);

            // Master switch card
            RoundedPanel masterCard = NewCard(28, 244, 944, 66);
            masterCard.BackColor = Color.FromArgb(15, 28, 48);
            Label mt = AddLabel(masterCard, "TUN 总闸", 12.5f, FontStyle.Bold, UiTheme.Text, 22, 9, 180, 24);
            AddLabel(masterCard, "唯一总开关 · 虚拟网卡 USG-TUN · 关闭后 Xray 与 TUN 停止；开启时 Chrome 永远只走美国，无直连", 8.8f, FontStyle.Regular, UiTheme.Muted, 22, 34, 760, 22);
            _masterState = AddLabel(masterCard, "已关闭", 9f, FontStyle.Bold, UiTheme.Subtle, 680, 19, 172, 24);
            _masterState.TextAlign = ContentAlignment.MiddleRight;
            _masterToggle = new ToggleSwitch();
            _masterToggle.Location = new Point(878, 19);
            _masterToggle.CheckedChanged += delegate
            {
                _service.SetMaster(_masterToggle.Checked);
                RefreshUi();
            };
            masterCard.Controls.Add(_masterToggle);

            // One optional switch; Chrome and extension protection are hard-locked.
            BuildSubCard(28, "系统代理", "其它软件经 TUN：国外走美国、国内直连；关闭后其它软件直连。", out _systemToggle, out _systemState);
            BuildLockedCard(342, "Chrome 仅美国", "强制锁定：TUN 总闸开着时，Chrome 只能走美国；美国通道断开即断网，不回落中国直连。", out _chromeState, "已锁定");
            BuildLockedCard(656, "扩展保护", "双重保险：扩展断线时 TUN 仍强制美国；TUN 异常时扩展 PAC 拒绝直连。", out _extState, "强制启用");

            _systemToggle.CheckedChanged += delegate
            {
                _service.SetSystemProxy(_systemToggle.Checked);
                RefreshUi();
            };
        }

        private void BuildSubCard(int x, string title, string desc, out ToggleSwitch toggle, out Label state)
        {
            RoundedPanel card = NewCard(x, 320, 300, 122);
            AddLabel(card, title, 11.5f, FontStyle.Bold, UiTheme.Text, 18, 12, 190, 24);
            AddLabel(card, desc, 8.4f, FontStyle.Regular, UiTheme.Muted, 18, 40, 264, 56);
            state = AddLabel(card, "", 8.2f, FontStyle.Bold, UiTheme.Subtle, 18, 96, 268, 18);
            toggle = new ToggleSwitch();
            toggle.Location = new Point(230, 14);
            card.Controls.Add(toggle);
        }

        private void BuildLockedCard(int x, string title, string desc, out Label state, string badgeText)
        {
            RoundedPanel card = NewCard(x, 320, 300, 122);
            AddLabel(card, title, 11.5f, FontStyle.Bold, UiTheme.Text, 18, 12, 186, 24);
            RoundedPanel badge = new RoundedPanel();
            badge.Location = new Point(202, 14);
            badge.Size = new Size(80, 22);
            badge.Radius = 11;
            badge.BackColor = Color.FromArgb(22, 48, 43);
            badge.BorderColor = Color.FromArgb(35, 84, 70);
            card.Controls.Add(badge);
            Label badgeLabel = new Label();
            badgeLabel.Dock = DockStyle.Fill;
            badgeLabel.Text = badgeText;
            badgeLabel.Font = UiTheme.Font(8f, FontStyle.Bold);
            badgeLabel.ForeColor = UiTheme.Green;
            badgeLabel.BackColor = Color.FromArgb(22, 48, 43);
            badgeLabel.TextAlign = ContentAlignment.MiddleCenter;
            badgeLabel.UseMnemonic = false;
            badge.Controls.Add(badgeLabel);
            AddLabel(card, desc, 8.4f, FontStyle.Regular, UiTheme.Muted, 18, 40, 264, 56);
            state = AddLabel(card, "", 8.2f, FontStyle.Bold, UiTheme.Subtle, 18, 96, 268, 18);
        }

        private void BuildFooter()
        {
            RoundedPanel diag = NewCard(28, 456, 944, 76);
            _diagXray = AddLabel(diag, "●  Xray", 9.2f, FontStyle.Bold, UiTheme.Subtle, 20, 12, 220, 22);
            _diagTun = AddLabel(diag, "●  USG-TUN", 9.2f, FontStyle.Bold, UiTheme.Subtle, 250, 12, 240, 22);
            _diagExt = AddLabel(diag, "●  扩展", 9.2f, FontStyle.Bold, UiTheme.Subtle, 500, 12, 300, 22);
            _footerNote = AddLabel(diag, "等待状态…", 8.6f, FontStyle.Regular, UiTheme.Muted, 20, 42, 800, 22);

            _probeButton = new Button();
            _probeButton.Text = "立即检测";
            _probeButton.Font = UiTheme.Font(9f, FontStyle.Bold);
            _probeButton.Size = new Size(104, 32);
            _probeButton.Location = new Point(818, 20);
            _probeButton.FlatStyle = FlatStyle.Flat;
            _probeButton.FlatAppearance.BorderSize = 1;
            _probeButton.FlatAppearance.BorderColor = Color.FromArgb(45, 70, 98);
            _probeButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(26, 46, 72);
            _probeButton.BackColor = Color.FromArgb(20, 35, 57);
            _probeButton.ForeColor = UiTheme.Text;
            _probeButton.Cursor = Cursors.Hand;
            _probeButton.TabStop = false;
            _probeButton.Click += delegate
            {
                _service.RequestProbe();
                _probeButton.Enabled = false;
                _probeButton.Text = "检测中…";
            };
            diag.Controls.Add(_probeButton);
        }

        private void BuildLogs()
        {
            RoundedPanel logCard = NewCard(28, 544, 944, 110);
            AddLabel(logCard, "运行日志", 8.8f, FontStyle.Bold, UiTheme.Subtle, 18, 9, 200, 18);
            AddLabel(logCard, "最近 5 条", 8.2f, FontStyle.Regular, UiTheme.Subtle, 820, 9, 100, 18).TextAlign = ContentAlignment.MiddleRight;

            _logList = new ListBox();
            _logList.Location = new Point(14, 30);
            _logList.Size = new Size(912, 68);
            _logList.BackColor = UiTheme.LogBg;
            _logList.ForeColor = Color.FromArgb(176, 194, 214);
            _logList.BorderStyle = BorderStyle.None;
            _logList.Font = UiTheme.Mono(8.5f);
            _logList.DrawMode = DrawMode.OwnerDrawFixed;
            _logList.ItemHeight = 18;
            _logList.IntegralHeight = false;
            _logList.SelectionMode = SelectionMode.None;
            _logList.TabStop = false;
            _logList.DrawItem += delegate(object sender, DrawItemEventArgs e)
            {
                if (e.Index < 0) return;
                e.Graphics.FillRectangle(new SolidBrush(UiTheme.LogBg), e.Bounds);
                string text = _logList.Items[e.Index] == null ? "" : _logList.Items[e.Index].ToString();
                TextRenderer.DrawText(e.Graphics, text, e.Font, e.Bounds, Color.FromArgb(176, 194, 214),
                    TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };
            logCard.Controls.Add(_logList);
        }

        private void SetupTray()
        {
            if (_trayReady) return;
            _trayMenu = new ContextMenuStrip();
            ToolStripMenuItem showItem = new ToolStripMenuItem("显示 US Guard");
            showItem.Font = new Font(showItem.Font, FontStyle.Bold);
            showItem.Click += delegate { ShowMain(); };
            _trayMasterItem = new ToolStripMenuItem("关闭保护（TUN 总闸）");
            _trayMasterItem.Click += delegate
            {
                GuardSnapshot snap = _service.GetSnapshot();
                _service.SetMaster(!snap.Settings.MasterOn);
            };
            ToolStripMenuItem probeItem = new ToolStripMenuItem("立即检测出口");
            probeItem.Click += delegate { _service.RequestProbe(); };
            _trayTestItem = new ToolStripMenuItem("测试模式（代理停摆）");
            _trayTestItem.Click += delegate
            {
                GuardSnapshot snap = _service.GetSnapshot();
                _service.SetTestMode(!snap.Settings.TestModeOn);
            };
            _trayShowOnStartupItem = new ToolStripMenuItem("开机时显示主窗口");
            _trayShowOnStartupItem.Click += delegate
            {
                GuardSnapshot snap = _service.GetSnapshot();
                _service.SetShowOnStartup(!snap.Settings.ShowOnStartup);
            };
            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出 US Guard（停止代理与守护）");
            exitItem.Click += delegate { ExitApplication(); };
            _trayMenu.Items.Add(showItem);
            _trayMenu.Items.Add(_trayMasterItem);
            _trayMenu.Items.Add(probeItem);
            _trayMenu.Items.Add(_trayTestItem);
            _trayMenu.Items.Add(_trayShowOnStartupItem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(exitItem);
            _trayMenu.Opening += delegate
            {
                GuardSnapshot snap = _service.GetSnapshot();
                _trayMasterItem.Text = snap.Settings.MasterOn ? "关闭保护（TUN 总闸）" : "开启保护（TUN 总闸）";
                _trayMasterItem.Enabled = !snap.Settings.TestModeOn;
                _trayTestItem.Checked = snap.Settings.TestModeOn;
                _trayShowOnStartupItem.Checked = snap.Settings.ShowOnStartup;
            };

            _tray = new NotifyIcon();
            _tray.Icon = AppIcon.CreateIcon(32);
            _tray.Text = "US Guard";
            _tray.ContextMenuStrip = _trayMenu;
            _tray.DoubleClick += delegate { ShowMain(); };
            _tray.Visible = true;
            _trayReady = true;

            // Start the request pipe only after the form exists; the service already
            // runs independently, so this ordering is just for tray responsiveness.
            RefreshUi();
        }

        private void OpenProxyDialog()
        {
            ProxyProfile current = _service.GetActiveProfile();
            using (ProxyForm dlg = new ProxyForm(current))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (dlg.DeleteRequested && current != null)
                    {
                        _service.RemoveProfile(current.Id);
                    }
                    else if (dlg.ResultProfile != null)
                    {
                        _service.SaveCustomProfile(dlg.ResultProfile);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "保存自定义代理失败：\r\n" + ex.Message, "US Guard", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            RefreshUi();
        }

        private void SyncNodeCombo(GuardSnapshot s)
        {
            List<string> names = new List<string>();
            List<string> ids = new List<string>();
            names.Add(s.Settings.NodeName);
            ids.Add("default");
            if (s.Settings.CustomProxies != null)
            {
                for (int i = 0; i < s.Settings.CustomProxies.Count; i++)
                {
                    ProxyProfile p = s.Settings.CustomProxies[i];
                    if (p == null) continue;
                    names.Add(p.Name);
                    ids.Add(p.Id);
                }
            }
            string sig = String.Join("\n", names.ToArray()) + "\n#" + String.Join("\n", ids.ToArray());
            if (sig != _nodeSignature)
            {
                _nodeSignature = sig;
                _nodeIds.Clear();
                _nodeIds.AddRange(ids);
                _syncingNodes = true;
                _nodeCombo.BeginUpdate();
                _nodeCombo.Items.Clear();
                for (int i = 0; i < names.Count; i++) _nodeCombo.Items.Add(names[i]);
                _nodeCombo.EndUpdate();
                _syncingNodes = false;
            }
            int want = _nodeIds.IndexOf(s.Settings.ActiveProfileId ?? "default");
            if (want < 0) want = 0;
            if (_nodeCombo.SelectedIndex != want)
            {
                _syncingNodes = true;
                _nodeCombo.SelectedIndex = want;
                _syncingNodes = false;
            }
        }

        private void RefreshUi()
        {
            if (IsDisposed) return;
            GuardSnapshot s;
            try { s = _service.GetSnapshot(); }
            catch { return; }

            bool master = s.Settings.MasterOn;
            bool testMode = s.Settings.TestModeOn;
            _masterToggle.SetCheckedSilent(master);
            _masterToggle.Enabled = !testMode;
            _systemToggle.Enabled = master && !testMode;
            _systemToggle.SetCheckedSilent(master && s.Settings.SystemProxyOn);
            _testToggle.SetCheckedSilent(testMode);
            SyncNodeCombo(s);

            _phaseTitle.Text = s.PhaseTitle;
            _phaseDetail.Text = s.PhaseDetail;
            _phaseDetail.ForeColor = s.Phase == "error" ? UiTheme.Red : (testMode ? UiTheme.Amber : UiTheme.Muted);

            Color phaseColor;
            string pillText;
            Color pillTextColor = UiTheme.Bg;
            switch (s.Phase)
            {
                case "protected": phaseColor = UiTheme.Green; pillText = "美国在线"; break;
                case "test": phaseColor = UiTheme.Amber; pillText = "测试模式"; break;
                case "degraded": phaseColor = UiTheme.Amber; pillText = "出口待验证"; break;
                case "error": phaseColor = UiTheme.Red; pillText = "保护异常"; pillTextColor = Color.White; break;
                case "idle": phaseColor = UiTheme.Accent; pillText = "TUN 待命"; break;
                case "off": phaseColor = UiTheme.Gray; pillText = "已关闭"; pillTextColor = Color.White; break;
                default: phaseColor = UiTheme.Accent; pillText = "启动中"; break;
            }
            _phasePill.BackColor = phaseColor;
            _phasePill.BorderColor = phaseColor;
            _phasePillText.BackColor = phaseColor;
            _phasePillText.ForeColor = pillTextColor;
            _phasePillText.Text = pillText;
            if (_tray != null && _lastTrayPhase != s.Phase)
            {
                _lastTrayPhase = s.Phase;
                try { _tray.Icon = AppIcon.CreateStatusIcon(32, phaseColor); } catch { }
            }

            if (!master || testMode)
            {
                _ipValue.Text = "—";
                _locValue.Text = "—";
                _rttValue.Text = "—";
                _rttValue.ForeColor = UiTheme.Muted;
                _latencyValue.Text = "—";
                _latencyValue.ForeColor = UiTheme.Muted;
            }
            else
            {
                _ipValue.Text = String.IsNullOrEmpty(s.ExitIp) ? "—" : s.ExitIp;
                _rttValue.Text = s.RttMs > 0 ? s.RttMs + " ms" : "—";
                _rttValue.ForeColor = s.RttMs <= 0 ? UiTheme.Muted : (s.RttMs <= 350 ? UiTheme.Green : UiTheme.Amber);
                if (s.ProbeOk)
                {
                    string location = s.City;
                    if (!String.IsNullOrEmpty(s.Country)) location = String.IsNullOrEmpty(location) ? s.Country : location + ", " + s.Country;
                    _locValue.Text = String.IsNullOrEmpty(location) ? s.Settings.LocationLabel : location;
                    _latencyValue.Text = s.LatencyMs + " ms";
                    _latencyValue.ForeColor = s.LatencyMs > 0 && s.LatencyMs <= 1200 ? UiTheme.Green : UiTheme.Amber;
                }
                else
                {
                    _locValue.Text = "—";
                    _latencyValue.Text = "—";
                    _latencyValue.ForeColor = UiTheme.Muted;
                }
            }

            Color masterColor = master ? (s.TunReady ? UiTheme.Green : (String.IsNullOrEmpty(s.LastError) ? UiTheme.Amber : UiTheme.Red)) : UiTheme.Subtle;
            _masterState.Text = master ? (s.TunReady ? "在线 · 已接管" : (String.IsNullOrEmpty(s.LastError) ? "正在启动…" : "启动异常")) : "已关闭";
            _masterState.ForeColor = masterColor;

            if (!master)
            {
                _systemState.Text = "等待 TUN 总闸";
                _systemState.ForeColor = UiTheme.Subtle;
            }
            else if (!s.Settings.SystemProxyOn)
            {
                _systemState.Text = "已关闭 · 其它软件直连";
                _systemState.ForeColor = UiTheme.Muted;
            }
            else if (s.TunReady)
            {
                _systemState.Text = "已生效 · 国外美国 / 国内直连";
                _systemState.ForeColor = UiTheme.Green;
            }
            else
            {
                _systemState.Text = "正在应用…";
                _systemState.ForeColor = UiTheme.Amber;
            }

            if (testMode)
            {
                _chromeState.Text = "测试模式 · Chrome 强制断网（无直连）";
                _chromeState.ForeColor = UiTheme.Amber;
            }
            else if (!master)
            {
                _chromeState.Text = "等待 TUN 总闸";
                _chromeState.ForeColor = UiTheme.Subtle;
            }
            else if (s.TunReady)
            {
                _chromeState.Text = "强制锁定 · 无中国直连路径";
                _chromeState.ForeColor = UiTheme.Green;
            }
            else
            {
                _chromeState.Text = "强制锁定 · 通道异常时直接断网";
                _chromeState.ForeColor = UiTheme.Amber;
            }

            if (testMode)
            {
                _extState.Text = s.ExtensionConnected
                    ? "已连接 v" + s.ExtensionVersion + " · 断网锁定中"
                    : "强制启用 · 等待扩展连接（Chrome 断网）";
                _extState.ForeColor = UiTheme.Amber;
            }
            else if (!master)
            {
                _extState.Text = "等待 TUN 总闸";
                _extState.ForeColor = UiTheme.Subtle;
            }
            else if (!s.ExtensionConnected)
            {
                _extState.Text = "强制启用 · 扩展未连接（TUN 仍强制美国）";
                _extState.ForeColor = UiTheme.Amber;
            }
            else if (s.ExtensionHealthy)
            {
                _extState.Text = "已连接 v" + s.ExtensionVersion + " · 双重锁定";
                _extState.ForeColor = UiTheme.Green;
            }
            else if (s.PendingExtCommand)
            {
                _extState.Text = "已连接 v" + s.ExtensionVersion + " · 正在同步锁定…";
                _extState.ForeColor = UiTheme.Amber;
            }
            else
            {
                _extState.Text = "已连接 v" + s.ExtensionVersion + " · 锁定生效";
                _extState.ForeColor = UiTheme.Amber;
            }

            _diagXray.Text = "●  Xray  " + (testMode ? "已停摆" : (s.XrayReady ? "运行中" : (master ? (String.IsNullOrEmpty(s.LastError) ? "启动中" : "异常") : "已停止")));
            _diagXray.ForeColor = testMode ? UiTheme.Amber : (s.XrayReady ? UiTheme.Green : (master ? UiTheme.Amber : UiTheme.Subtle));
            _diagTun.Text = "●  USG-TUN  " + (testMode ? "已停摆" : (s.TunReady ? "在线" : (s.TunProcessAlive ? "启动中" : (master ? "未就绪" : "已停止"))));
            _diagTun.ForeColor = testMode ? UiTheme.Amber : (s.TunReady ? UiTheme.Green : (master ? UiTheme.Amber : UiTheme.Subtle));
            if (s.ExtensionConnected) _diagExt.Text = "●  扩展  已连接 v" + s.ExtensionVersion + (testMode ? " · 断网锁定" : "");
            else _diagExt.Text = "●  扩展  " + (testMode ? "等待连接" : "未连接");
            _diagExt.ForeColor = s.ExtensionConnected && (s.ExtensionHealthy || testMode) ? (testMode ? UiTheme.Amber : UiTheme.Green) : UiTheme.Amber;

            if (testMode)
            {
                _footerNote.Text = "测试模式：Xray 与 USG-TUN 已停摆；Chrome 扩展保持启用并锁定断网，关闭测试开关恢复";
                _footerNote.ForeColor = UiTheme.Amber;
            }
            else if (!String.IsNullOrEmpty(s.LastError))
            {
                _footerNote.Text = "错误：" + s.LastError;
                _footerNote.ForeColor = UiTheme.Red;
            }
            else if (master && s.LastProbeAt != DateTime.MinValue && !s.ProbeOk)
            {
                _footerNote.Text = "检测：" + (String.IsNullOrEmpty(s.ProbeError) ? "出口尚待验证" : s.ProbeError);
                _footerNote.ForeColor = UiTheme.Amber;
            }
            else if (s.LastProbeAt != DateTime.MinValue)
            {
                _footerNote.Text = "最近检测 " + s.LastProbeAt.ToString("HH:mm:ss") + " · "
                    + (s.ProbeOk ? "出口验证通过（" + s.ProbeSource + "）" : "等待验证");
                _footerNote.ForeColor = UiTheme.Muted;
            }
            else
            {
                _footerNote.Text = master ? "正在等待首次出口检测…" : "尚未检测";
                _footerNote.ForeColor = UiTheme.Subtle;
            }

            bool canProbe = master && !testMode && s.XrayReady && s.TunReady;
            if (canProbe && !_probeButton.Enabled && _probeButton.Text != "立即检测")
            {
                _probeButton.Enabled = true;
                _probeButton.Text = "立即检测";
            }
            else if (!canProbe)
            {
                _probeButton.Enabled = false;
                if (_probeButton.Text != "立即检测") _probeButton.Text = "立即检测";
            }

            List<string> lines = new List<string>();
            for (int i = 0; i < s.Logs.Count && i < 5; i++)
            {
                lines.Add(s.Logs[i].Time.ToString("HH:mm:ss") + "  " + s.Logs[i].Message);
            }
            string signature = String.Join("\n", lines.ToArray());
            if (signature != _lastLogSignature)
            {
                _lastLogSignature = signature;
                _logList.BeginUpdate();
                _logList.Items.Clear();
                for (int i = 0; i < lines.Count; i++) _logList.Items.Add(lines[i]);
                _logList.EndUpdate();
            }

            string windowTitle = "US Guard · " + s.PhaseTitle;
            if (windowTitle != _lastWindowTitle)
            {
                _lastWindowTitle = windowTitle;
                Text = windowTitle;
            }

            if (_tray != null)
            {
                string trayText = "US Guard";
                if (testMode) trayText = "US Guard · 测试模式（断网）";
                else if (!master) trayText = "US Guard · 已关闭";
                else if (s.Phase == "protected") trayText = "US Guard · 美国保护中";
                else if (s.Phase == "degraded") trayText = "US Guard · 出口待验证";
                else if (s.Phase == "error") trayText = "US Guard · 保护异常";
                else if (s.Phase == "idle") trayText = "US Guard · TUN 待命";
                else trayText = "US Guard · 启动中";
                if (trayText.Length > 63) trayText = trayText.Substring(0, 63);
                if (trayText != _lastTrayText)
                {
                    _lastTrayText = trayText;
                    try { _tray.Text = trayText; } catch { }
                }
                if (_startHidden && !_startupBalloonShown && s.Phase != "starting")
                {
                    _startupBalloonShown = true;
                    try
                    {
                        string body = s.Phase == "protected"
                            ? "美国出口保护中 · 点击托盘图标查看主界面"
                            : s.PhaseTitle + " · 点击托盘图标查看详情";
                        _tray.ShowBalloonTip(4000, "US Guard · " + s.PhaseTitle, body,
                            s.Phase == "protected" ? ToolTipIcon.Info : ToolTipIcon.Warning);
                    }
                    catch { }
                }
            }
        }
    }
}
