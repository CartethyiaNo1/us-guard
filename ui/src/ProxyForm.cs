using System;
using System.Drawing;
using System.Windows.Forms;

namespace USGuard
{
    public class ProxyForm : Form
    {
        private readonly ProxyProfile _current;
        private ComboBox _kind;
        private TextBox _name;
        private TextBox _input;
        private Label _hint;
        private Button _btnPreview;
        private Button _btnSave;
        private Button _btnCancel;
        private Button _btnDelete;
        private ProxyProfile _parsed;

        public ProxyProfile ResultProfile { get; private set; }
        public bool DeleteRequested { get; private set; }

        public ProxyForm(ProxyProfile current)
        {
            _current = current;
            InitializeForm();
            BuildUi();
        }

        private void InitializeForm()
        {
            Text = "自定义代理";
            ClientSize = new Size(540, 520);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = UiTheme.Bg;
            ForeColor = UiTheme.Text;
            Font = UiTheme.Font(9f, FontStyle.Regular);
            AutoScaleMode = AutoScaleMode.None;
            try { Icon = AppIcon.CreateIcon(32); } catch { }
        }

        private Label AddLabel(string text, float size, FontStyle style, Color color, int x, int y, int w, int h)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = UiTheme.Font(size, style);
            l.ForeColor = color;
            l.BackColor = UiTheme.Bg;
            l.AutoSize = false;
            l.UseMnemonic = false;
            l.Location = new Point(x, y);
            l.Size = new Size(w, h);
            l.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(l);
            return l;
        }

        private Button AddButton(string text, int x, int y, int w, bool primary)
        {
            Button b = new Button();
            b.Text = text;
            b.Font = UiTheme.Font(9f, FontStyle.Bold);
            b.Location = new Point(x, y);
            b.Size = new Size(w, 34);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = primary ? UiTheme.Accent : Color.FromArgb(45, 70, 98);
            b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(37, 130, 190) : Color.FromArgb(26, 46, 72);
            b.BackColor = primary ? Color.FromArgb(14, 116, 174) : Color.FromArgb(20, 35, 57);
            b.ForeColor = UiTheme.Text;
            b.Cursor = Cursors.Hand;
            b.TabStop = false;
            Controls.Add(b);
            return b;
        }

        private void BuildUi()
        {
            AddLabel("自定义代理", 18f, FontStyle.Bold, UiTheme.Text, 22, 14, 400, 30);
            string subtitle = _current == null
                ? "粘贴一个代理地址或单条分享链接。支持 HTTP/HTTPS/SOCKS5/SOCKS5H 的常见写法，也支持 VLESS / VMess / Trojan / Shadowsocks 分享链接。"
                : "当前自定义节点：" + _current.Name + "。保存新节点会立即切换；删除会切回默认美国 VPS。";
            Label sub = AddLabel(subtitle, 8.8f, FontStyle.Regular, UiTheme.Muted, 22, 48, 496, 42);
            sub.TextAlign = ContentAlignment.TopLeft;

            Label examples = AddLabel(
                "socks5://user:pass@host:port     socks5h://host:port\r\n" +
                "host:port     user:pass@host:port     host:port:user:pass\r\n" +
                "vless://...     vmess://...     trojan://...     ss://...",
                8.2f, FontStyle.Regular, UiTheme.Accent, 22, 94, 496, 58);
            examples.Font = UiTheme.Mono(8.2f);
            examples.TextAlign = ContentAlignment.TopLeft;

            AddLabel("类型（简单格式时生效）", 8.5f, FontStyle.Bold, UiTheme.Muted, 22, 164, 240, 18);
            _kind = new ComboBox();
            _kind.Location = new Point(22, 186);
            _kind.Size = new Size(244, 28);
            _kind.DropDownStyle = ComboBoxStyle.DropDownList;
            _kind.FlatStyle = FlatStyle.Flat;
            _kind.BackColor = Color.FromArgb(13, 26, 43);
            _kind.ForeColor = UiTheme.Text;
            _kind.Font = UiTheme.Font(9f, FontStyle.Regular);
            _kind.Items.AddRange(new object[] { "自动识别", "SOCKS5 / SOCKS5H", "HTTP", "HTTPS", "VLESS / VMess / Trojan / SS 分享链接（自动识别）" });
            _kind.SelectedIndex = 0;
            _kind.SelectedIndexChanged += delegate { InvalidateParse(); };
            Controls.Add(_kind);

            AddLabel("节点名称（可选）", 8.5f, FontStyle.Bold, UiTheme.Muted, 282, 164, 236, 18);
            _name = new TextBox();
            _name.Location = new Point(282, 186);
            _name.Size = new Size(236, 28);
            _name.BackColor = Color.FromArgb(13, 26, 43);
            _name.ForeColor = UiTheme.Text;
            _name.BorderStyle = BorderStyle.FixedSingle;
            _name.Font = UiTheme.Font(9f, FontStyle.Regular);
            _name.TextChanged += delegate { InvalidateParse(); };
            Controls.Add(_name);

            AddLabel("代理地址 / 分享链接", 8.5f, FontStyle.Bold, UiTheme.Muted, 22, 228, 300, 18);
            _input = new TextBox();
            _input.Location = new Point(22, 250);
            _input.Size = new Size(496, 148);
            _input.Multiline = true;
            _input.AcceptsReturn = true;
            _input.ScrollBars = ScrollBars.Vertical;
            _input.WordWrap = true;
            _input.BackColor = UiTheme.LogBg;
            _input.ForeColor = UiTheme.Text;
            _input.BorderStyle = BorderStyle.FixedSingle;
            _input.Font = UiTheme.Mono(9.5f);
            _input.TextChanged += delegate { InvalidateParse(); };
            Controls.Add(_input);

            _hint = AddLabel("解析结果会显示在这里。点「解析预览」确认识别到的协议、地址、端口后再保存。", 8.5f, FontStyle.Regular, UiTheme.Subtle, 22, 406, 496, 52);
            _hint.TextAlign = ContentAlignment.TopLeft;

            _btnDelete = AddButton("删除当前自定义节点", 22, 468, 180, false);
            _btnDelete.ForeColor = Color.FromArgb(248, 113, 113);
            _btnDelete.Visible = _current != null;
            _btnDelete.Click += delegate
            {
                if (_current == null) return;
                DialogResult confirm = MessageBox.Show(this, "删除自定义节点「" + _current.Name + "」并切回默认美国 VPS？", "US Guard",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (confirm == DialogResult.Yes)
                {
                    DeleteRequested = true;
                    DialogResult = DialogResult.OK;
                    Close();
                }
            };

            _btnPreview = AddButton("解析预览", 228, 468, 84, false);
            _btnPreview.Click += delegate { ParsePreview(true); };
            _btnSave = AddButton("保存并切换", 320, 468, 104, true);
            _btnSave.Click += delegate { SaveProfile(); };
            _btnCancel = AddButton("取消", 432, 468, 86, false);
            _btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            CancelButton = _btnCancel;
        }

        private void InvalidateParse()
        {
            _parsed = null;
            if (_hint == null) return;
            _hint.ForeColor = UiTheme.Subtle;
            _hint.Text = "输入已变化，请点「解析预览」重新确认。";
        }

        private string PreferredKind()
        {
            switch (_kind.SelectedIndex)
            {
                case 1: return "socks";
                case 2: return "http";
                case 3: return "https";
                default: return "";
            }
        }

        private bool ParsePreview(bool updateHint)
        {
            try
            {
                ProxyProfile p = ProxyParser.Parse(_input.Text, PreferredKind(), _name.Text);
                XrayConfigBuilder.BuildOutbound(p);
                _parsed = p;
                if (updateHint)
                {
                    string kind = p.Kind.ToUpperInvariant();
                    if (p.Kind == "http" || p.Kind == "socks") kind = p.Kind == "http" ? "HTTP" : "SOCKS5";
                    if (!String.IsNullOrEmpty(p.Security) && p.Security != "none") kind += " + " + p.Security.ToUpperInvariant();
                    if (p.Kind == "vless" || p.Kind == "vmess" || p.Kind == "trojan")
                        kind += " + " + (String.IsNullOrEmpty(p.Network) ? "tcp" : p.Network.ToUpperInvariant());
                    string account = !String.IsNullOrEmpty(p.Username) ? " · 账号 " + p.Username : "";
                    _hint.ForeColor = UiTheme.Green;
                    _hint.Text = "已识别：" + kind + " · " + p.Address + ":" + p.Port + account + " · " + p.Name;
                }
                return true;
            }
            catch (Exception ex)
            {
                _parsed = null;
                if (updateHint)
                {
                    _hint.ForeColor = UiTheme.Red;
                    _hint.Text = "解析失败：" + ex.Message;
                }
                return false;
            }
        }

        private void SaveProfile()
        {
            if (_parsed == null && !ParsePreview(true)) return;
            ResultProfile = _parsed.Clone();
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
