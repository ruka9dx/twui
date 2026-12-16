// Settings dialog for Control Panel for Twitter,
// modelled on CPT's official options page: collapsible
// groups in the official order with the official
// Japanese labels, indented sub-options, and a search
// box. The structure comes from settings-meta.json,
// extracted from the official v4.99.8 release
// (options.html groups, default-settings.js,
// schemas.js, the Japanese locale).
//
// The form is built once and reused; SetConfig pushes
// the current values in before each opening, so there
// is no rebuild cost (and no freeze) when opening it.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Twui
{
    internal sealed class SettingsForm
        : Form, IMessageFilter
    {
        private sealed class SelectItem
        {
            public string Value;
            public string Label;
            public override string ToString()
            {
                return Label;
            }
        }

        // A fully custom-drawn select. The native
        // ComboBox kept leaking its rectangular border
        // outside any rounded region and its dropdown
        // button always rendered light, so the closed
        // field is a panel with a painted border and
        // the dropdown is a borderless form + listbox.
        private sealed class SelectBox : Panel
        {
            public readonly List<SelectItem> Items =
                new List<SelectItem>();
            public string Value { get; private set; }
            public string CurrentLabel { get; private set; }
            public event EventHandler ValueChanged;
            private readonly Label _text = new Label();
            private Form _drop;

            public SelectBox()
            {
                BackColor = Field;
                Cursor = Cursors.Hand;
                _text.AutoSize = false;
                _text.ForeColor = Color.White;
                _text.TextAlign =
                    ContentAlignment.MiddleLeft;
                _text.Location = new Point(8, 0);
                _text.Cursor = Cursors.Hand;
                Controls.Add(_text);
                var chev = new Label
                {
                    Text = "▾",
                    ForeColor =
                        Color.FromArgb(180, 180, 190),
                    AutoSize = false,
                    TextAlign =
                        ContentAlignment.MiddleCenter,
                    Dock = DockStyle.Right,
                    Width = 24,
                    Cursor = Cursors.Hand,
                };
                Controls.Add(chev);
                EventHandler open =
                    (s, e) => ToggleDrop();
                Click += open;
                _text.Click += open;
                chev.Click += open;
                SizeChanged += (s, e) =>
                {
                    SetRegion(this, 6, 6, 6, 6);
                    _text.Size = new Size(
                        Math.Max(10, Width - 34), Height);
                    Invalidate();
                };
                SetRegion(this, 6, 6, 6, 6);
            }

            public void SetValue(string value)
            {
                foreach (var item in Items)
                {
                    if (item.Value == value)
                    {
                        Value = item.Value;
                        CurrentLabel = item.Label;
                        _text.Text = item.Label;
                        return;
                    }
                }
                if (Items.Count > 0)
                {
                    Value = Items[0].Value;
                    CurrentLabel = Items[0].Label;
                    _text.Text = Items[0].Label;
                }
            }

            private void ToggleDrop()
            {
                if (_drop != null)
                {
                    CloseDrop();
                    return;
                }
                OpenDrop();
            }

            private void OpenDrop()
            {
                // Match the dialog's font: the dropdown
                // is a separate form, so without this it
                // falls back to a different default font
                // and the item height (sized for that
                // font) clips the glyphs.
                int itemH = Font.Height + 12;
                var list = new ListBox
                {
                    Font = Font,
                    BackColor = Card,
                    ForeColor = Color.White,
                    BorderStyle = BorderStyle.None,
                    ItemHeight = itemH,
                    IntegralHeight = false,
                    Location = new Point(0, 0),
                };
                int idx = -1;
                for (int i = 0; i < Items.Count; i++)
                {
                    list.Items.Add(Items[i].Label);
                    if (Items[i].Value == Value) idx = i;
                }
                var form = new Form
                {
                    Font = Font,
                    FormBorderStyle =
                        FormBorderStyle.None,
                    ShowInTaskbar = false,
                    StartPosition =
                        FormStartPosition.Manual,
                    BackColor = Card,
                    TopMost = true,
                };
                int h = Math.Min(
                    Math.Max(Items.Count, 1) * itemH,
                    262);
                list.Size = new Size(Width, h);
                form.ClientSize = new Size(Width, h);
                form.Controls.Add(list);
                var pos = PointToScreen(
                    new Point(0, Height + 2));
                var area = Screen.FromControl(this)
                    .WorkingArea;
                if (pos.Y + h > area.Bottom)
                {
                    pos = PointToScreen(
                        new Point(0, -h - 2));
                }
                form.Location = pos;
                _drop = form;
                if (idx >= 0)
                {
                    list.SelectedIndex = idx;
                }
                list.MouseClick += (s, e) =>
                    Commit(list.SelectedIndex);
                list.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Escape)
                    {
                        CloseDrop();
                    }
                    else if (e.KeyCode == Keys.Enter)
                    {
                        Commit(list.SelectedIndex);
                    }
                };
                form.Deactivate +=
                    (s, e) => CloseDrop();
                form.Show();
                list.Focus();
            }

            private void Commit(int idx)
            {
                if (idx < 0 || idx >= Items.Count)
                {
                    CloseDrop();
                    return;
                }
                bool changed =
                    Items[idx].Value != Value;
                SetValue(Items[idx].Value);
                CloseDrop();
                if (changed)
                {
                    var handler = ValueChanged;
                    if (handler != null)
                    {
                        handler(
                            this, EventArgs.Empty);
                    }
                }
            }

            private void CloseDrop()
            {
                var form = _drop;
                _drop = null;
                if (form != null)
                {
                    form.Close();
                    form.Dispose();
                }
            }
        }

        // Wrap a text field in a rounded panel with a
        // painted border. A TextBox's own FixedSingle
        // border is a rectangle drawn at the window
        // edge, so a rounded region on the box itself
        // clipped its corners off; the box is now
        // borderless and the wrapper draws the frame.
        private static Panel WrapField(
            Control inner, int w, int h, int inset)
        {
            var wrap = new Panel
            {
                Width = w,
                Height = h,
                BackColor = Field,
            };
            inner.Location = new Point(inset, inset);
            inner.Size = new Size(
                w - inset * 2, h - inset * 2);
            wrap.Controls.Add(inner);
            wrap.SizeChanged += (s, e) =>
            {
                SetRegion(wrap, 6, 6, 6, 6);
                inner.Size = new Size(
                    Math.Max(
                        10, wrap.Width - inset * 2),
                    Math.Max(
                        10, wrap.Height - inset * 2));
                wrap.Invalidate();
            };
            SetRegion(wrap, 6, 6, 6, 6);
            return wrap;
        }

        private sealed class Row
        {
            public string Key;
            public string Type;      // bool | enum | text
            public string LabelText;
            public Panel Panel;
            public Control Editor;
            public object Current;
            public bool Match = true;
            public Row Parent;
        }

        private sealed class Group
        {
            public Panel Header;
            public Label Arrow;
            public Panel Body;
            public bool Expanded = true;
            public readonly List<Row> Rows = new List<Row>();
        }

        private static readonly Color Bg =
            Color.FromArgb(10, 10, 13);
        private static readonly Color Card =
            Color.FromArgb(20, 20, 25);
        private static readonly Color Field =
            Color.FromArgb(30, 30, 36);
        private static Color Accent
        {
            get { return Theme.Accent; }
        }

        private readonly List<Group> _groups =
            new List<Group>();
        private readonly List<Row> _rows = new List<Row>();
        private readonly CheckBox _enabledBox = new AccentCheckBox();
        private readonly TextBox _search = new TextBox();
        private readonly ComboBox _presetBox =
            new ComboBox();
        private Button _presetDeleteBtn;
        private string _presetDir;

        // Where user presets live
        // (cpt-presets.json), set by the host.
        public string PresetDir
        {
            get { return _presetDir; }
            set
            {
                _presetDir = value;
                RefreshPresetList();
            }
        }
        // Plain panels on purpose: a double-buffered
        // scroll surface cannot reuse shifted pixels,
        // so every animation step repainted the whole
        // viewport. With plain panels the OS bit-scrolls
        // like it does for scrollbar drags.
        private readonly Panel _scroll = new Panel();
        private readonly Panel _container = new Panel();
        // Smooth wheel scrolling: the target offset
        // the animation eases toward (-1 = idle).
        private int _wheelTarget = -1;
        private readonly Timer _wheelTimer = new Timer();
        private readonly Timer _filterTimer = new Timer();
        private Dictionary<string, object> _config =
            new Dictionary<string, object>();
        // Imported settings that have no editor row
        // (arrays, unknown keys): forwarded on OK.
        private readonly Dictionary<string, object>
            _importedExtras = new Dictionary<string, object>();

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(
            IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(
            IntPtr hwnd, string appName, string idList);

        // Dark title bar, same as the main window.
        // Applied on every handle creation: applying it
        // No focus rectangles (see MainForm).
        protected override bool ShowFocusCues
        {
            get { return false; }
        }

        // only in the constructor did not stick on this
        // dialog (its handle is recreated before the
        // first modal show).
        protected override void OnHandleCreated(
            EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(
                        Handle, 20, ref dark,
                        sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(
                        Handle, 19, ref dark,
                        sizeof(int));
                }
                // Rounded window corners (Windows 11).
                int round = 2;
                DwmSetWindowAttribute(
                    Handle, 33, ref round, sizeof(int));
            }
            catch { /* cosmetic only */ }
            try
            {
                // Dark scrollbar for the groups area.
                SetWindowTheme(
                    _scroll.Handle, "DarkMode_Explorer",
                    null);
            }
            catch { /* cosmetic only */ }
        }

        // Intercept wheel messages over the groups
        // area and turn them into eased target
        // scrolling (see the timer in the constructor).
        public bool PreFilterMessage(ref Message m)
        {
            const int WM_MOUSEWHEEL = 0x020A;
            if (m.Msg != WM_MOUSEWHEEL || !Visible)
            {
                return false;
            }
            try
            {
                var screen = _scroll.RectangleToScreen(
                    _scroll.ClientRectangle);
                if (!screen.Contains(Cursor.Position))
                {
                    return false;
                }
                int delta = (short)(
                    m.WParam.ToInt64() >> 16);
                int max = Math.Max(
                    0,
                    _scroll.AutoScrollMinSize.Height -
                    _scroll.ClientSize.Height);
                int current = _wheelTarget >= 0
                    ? _wheelTarget
                    : Math.Abs(
                        _scroll.AutoScrollPosition.Y);
                int step = Math.Max(
                    60, _scroll.ClientSize.Height / 4);
                _wheelTarget = Math.Max(
                    0, Math.Min(
                        max, current -
                        Math.Sign(delta) * step));
                // Cap the pending glide distance so a
                // fast wheel spin does not queue a long
                // floaty ride.
                int pos = Math.Abs(
                    _scroll.AutoScrollPosition.Y);
                _wheelTarget = Math.Max(
                    pos - 600,
                    Math.Min(pos + 600, _wheelTarget));
                if (!_wheelTimer.Enabled)
                {
                    _wheelTimer.Start();
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static Bitmap _gearBitmap;
        private static Icon _gearIcon;

        // A gear icon for this dialog's title bar,
        // drawn once (the app icon belongs to the
        // main window).
        internal static Icon GearIcon()
        {
            if (_gearIcon != null) return _gearIcon;
            _gearBitmap = GearBitmap(
                Color.FromArgb(231, 231, 234));
            _gearIcon =
                Icon.FromHandle(_gearBitmap.GetHicon());
            return _gearIcon;
        }

        // The gear glyph drawn in any color
        // (the title bars and the settings
        // button tint it with the accent).
        internal static Bitmap GearBitmap(
            Color color)
        {
            // Lucide "sliders-horizontal" (ISC).
            var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode =
                    SmoothingMode.AntiAlias;
                using (var pen = new Pen(color, 2.6f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, 4, 10, 28, 10);
                    g.DrawLine(pen, 4, 22, 28, 22);
                    using (var brush =
                        new SolidBrush(
                            Color.Black))
                    {
                        g.FillEllipse(brush,
                            18, 6, 8, 8);
                        g.FillEllipse(brush,
                            7, 18, 8, 8);
                    }
                    g.DrawEllipse(pen, 18, 6, 8, 8);
                    g.DrawEllipse(pen, 7, 18, 8, 8);
                }
            }
            return bmp;
        }

        // Rounded-corner region helpers (per-corner
        // radii; 0 keeps the corner square), so group
        // cards can round only their outer corners.
        private static GraphicsPath RoundedPath(
            Rectangle r, int tl, int tr, int br, int bl)
        {
            var path = new GraphicsPath();
            int right = r.Right, bottom = r.Bottom;
            path.StartFigure();
            path.AddLine(r.X + tl, r.Y, right - tr, r.Y);
            if (tr > 0)
            {
                path.AddArc(
                    right - 2 * tr, r.Y, 2 * tr, 2 * tr,
                    270, 90);
            }
            else
            {
                path.AddLine(right, r.Y, right, r.Y);
            }
            path.AddLine(right, r.Y + tr, right, bottom - br);
            if (br > 0)
            {
                path.AddArc(
                    right - 2 * br, bottom - 2 * br,
                    2 * br, 2 * br, 0, 90);
            }
            else
            {
                path.AddLine(right, bottom, right, bottom);
            }
            path.AddLine(right - br, bottom, r.X + bl, bottom);
            if (bl > 0)
            {
                path.AddArc(
                    r.X, bottom - 2 * bl, 2 * bl, 2 * bl,
                    90, 90);
            }
            else
            {
                path.AddLine(r.X, bottom, r.X, bottom);
            }
            path.AddLine(r.X, bottom - bl, r.X, r.Y + tl);
            if (tl > 0)
            {
                path.AddArc(
                    r.X, r.Y, 2 * tl, 2 * tl, 180, 90);
            }
            else
            {
                path.AddLine(r.X, r.Y, r.X, r.Y);
            }
            path.CloseFigure();
            return path;
        }

        // Weak keys: a plain static Dictionary held
        // every control (and its region) alive for
        // the life of the process.
        private static readonly
            System.Runtime.CompilerServices
                .ConditionalWeakTable<Control, string>
            RegionCache =
                new System.Runtime.CompilerServices
                    .ConditionalWeakTable<
                        Control, string>();

        private static void SetRegion(
            Control c, int tl, int tr, int br, int bl)
        {
            if (c.Width <= 0 || c.Height <= 0) return;
            // LayoutAll runs on every toggle/search
            // keystroke; rebuilding GDI regions for
            // controls whose size did not change was a
            // steady source of lag, so skip those.
            string key = c.Width + "x" + c.Height +
                ":" + tl + "," + tr + "," + br + "," + bl;
            string applied;
            if (RegionCache.TryGetValue(c, out applied) &&
                applied == key)
            {
                return;
            }
            RegionCache.Remove(c);
            RegionCache.Add(c, key);
            Region region;
            using (var path = RoundedPath(
                new Rectangle(0, 0, c.Width, c.Height),
                tl, tr, br, bl))
            {
                region = new Region(path);
            }
            var old = c.Region;
            c.Region = region;
            if (old != null) old.Dispose();
        }

        // Live apply: every change is sent to the page
        // the moment it is made, like the official
        // options page (no OK / reload cycle). The
        // payload is a partial config JSON:
        // {"settings": {...}} and/or {"enabled": bool}.
        public Action<string> ApplyConfig;

        // Raised by the Close button when this form
        // is hosted inside another window; the host
        // then hides itself. Standalone, the button
        // closes this form as before.
        public event Action CloseRequested;

        // True while SetConfig/Import push values into
        // the editors, so programmatic changes do not
        // bounce back to the page as user edits.
        private bool _suppressApply;
        private readonly Timer _textTimer = new Timer();
        private Row _pendingTextRow;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(
            IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        public SettingsForm(Dictionary<string, object> root)
        {
            Load += (s, e) =>
                Theme.DarkScrollbars(this);
            Text = Loc.T("Control Panel for Twitter 設定");
            try { Icon = GearIcon(); }
            catch { /* icon is cosmetic */ }
            ClientSize = new Size(620, 700);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Bg;
            ForeColor = Color.White;
            Font = new Font("Yu Gothic UI", 9f);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;

            var meta = ParseSettings(root);
            var byKey =
                new Dictionary<string, Dictionary<string, object>>();
            foreach (var m in meta) byKey[Convert.ToString(m["key"])] = m;
            var selectLabels = ParseSelectLabels(root);

            SuspendLayout();

            // --- top bar: master switch + search ---
            var top = new Panel
            {
                Dock = DockStyle.Top,
                Height = 114,
                BackColor = Bg,
            };
            _enabledBox.Text =
                Loc.T("Control Panel for Twitter を有効にする");
            _enabledBox.AutoSize = true;
            _enabledBox.Location = new Point(14, 10);
            _enabledBox.ForeColor = Color.White;
            _enabledBox.Checked = true;
            top.Controls.Add(_enabledBox);
            var exportBtn = MakeButton(Loc.T("エクスポート"), 100, false);
            exportBtn.Location = new Point(386, 6);
            exportBtn.Click += (s, e) => ExportSettings();
            top.Controls.Add(exportBtn);
            var importBtn = MakeButton(Loc.T("インポート"), 100, false);
            importBtn.Location = new Point(492, 6);
            importBtn.Click += (s, e) => ImportSettings();
            top.Controls.Add(importBtn);
            _search.BackColor = Field;
            _search.ForeColor = Color.White;
            _search.BorderStyle = BorderStyle.None;
            _filterTimer.Interval = 120;
            _filterTimer.Tick += (s, e) =>
            {
                _filterTimer.Stop();
                ApplyFilter();
            };
            FormClosed += (s, e) =>
            {
                _filterTimer.Stop();
                _filterTimer.Dispose();
            };
            _search.TextChanged += (s, e) =>
            {
                _filterTimer.Stop();
                _filterTimer.Start();
            };
            var searchWrap = WrapField(_search, 320, 23, 3);
            searchWrap.Location = new Point(14, 40);
            top.Controls.Add(searchWrap);

            // Preset row, between the search box
            // and the first group: built-in
            // presets (CPT defaults and the
            // author's own) plus user presets
            // saved from the current settings.
            // Type a new name in the box and
            // press save to create one.
            var presetLabel = new Label
            {
                Text = Loc.T("プリセット"),
                AutoSize = true,
                ForeColor = Color.White,
                Location = new Point(14, 80),
                BackColor = Color.Transparent,
            };
            top.Controls.Add(presetLabel);
            _presetBox.Location = new Point(84, 76);
            _presetBox.Width = 200;
            _presetBox.FlatStyle = FlatStyle.Flat;
            _presetBox.BackColor = Field;
            _presetBox.ForeColor = Color.White;
            _presetBox.DropDownStyle =
                ComboBoxStyle.DropDown;
            top.Controls.Add(_presetBox);
            var presetApplyBtn = MakeButton(
                Loc.T("適用"), 70, true);
            presetApplyBtn.Location =
                new Point(292, 74);
            presetApplyBtn.Click +=
                (s, e) => ApplyPreset();
            top.Controls.Add(presetApplyBtn);
            var presetSaveBtn = MakeButton(
                Loc.T("現在の設定を保存"), 118,
                false);
            presetSaveBtn.Location =
                new Point(370, 74);
            presetSaveBtn.Click +=
                (s, e) => SavePreset();
            top.Controls.Add(presetSaveBtn);
            _presetDeleteBtn = MakeButton(
                Loc.T("削除"), 70, false);
            _presetDeleteBtn.Location =
                new Point(496, 74);
            _presetDeleteBtn.Click +=
                (s, e) => DeletePreset();
            top.Controls.Add(_presetDeleteBtn);
            _presetBox.TextChanged += (s, e) =>
                UpdatePresetButtons();
            RefreshPresetList();
            Controls.Add(top);
            SendMessage(_search.Handle, 0x1501, IntPtr.Zero,
                        Loc.T("設定を検索"));

            // No bottom bar: changes apply live,
            // and the host's own close button
            // dismisses the window.

            // --- scrollable groups ---
            _scroll.Dock = DockStyle.Fill;
            _scroll.AutoScroll = true;
            _scroll.BackColor = Bg;
            _container.BackColor = Bg;
            _container.Location = new Point(0, 0);
            _container.Width = 596;
            _scroll.Controls.Add(_container);
            Controls.Add(_scroll);
            // The Fill panel must dock LAST. Added after
            // the top/bottom bars it otherwise docks
            // first and extends underneath them, hiding
            // the first group header and row behind the
            // top bar (and the last group at the bottom).
            Controls.SetChildIndex(_scroll, 0);
            _scroll.Resize += (s, e) =>
            {
                _container.Width = Math.Max(
                    300, _scroll.ClientSize.Width - 4);
                LayoutAll();
            };
            Shown += (s, e) =>
            {
                // Keep initial focus in the top bar so the
                // scroll area is not pulled down to a
                // focused row when the dialog opens.
                ActiveControl = _search;
                _scroll.AutoScrollPosition = new Point(0, 0);
            };
            // Smooth scrolling: ease the offset toward
            // the wheel target instead of jumping in
            // large steps (the stock AutoScroll wheel
            // handling is chunky).
            // Small steps (<=48px) at a short interval:
            // a step larger than the exposed strip
            // forces a full-viewport repaint, while
            // small steps let the OS shift the existing
            // pixels and repaint only the entering
            // strip — the same fast path a scrollbar
            // drag uses.
            _wheelTimer.Interval = 16;
            _wheelTimer.Tick += (s, e) =>
            {
                if (_wheelTarget < 0)
                {
                    _wheelTimer.Stop();
                    return;
                }
                int current = Math.Abs(
                    _scroll.AutoScrollPosition.Y);
                int diff = _wheelTarget - current;
                if (Math.Abs(diff) <= 3)
                {
                    _scroll.AutoScrollPosition =
                        new Point(0, _wheelTarget);
                    _wheelTarget = -1;
                    _wheelTimer.Stop();
                    return;
                }
                int step = (int)(diff * 0.45);
                step = Math.Max(
                    -48, Math.Min(48, step));
                if (step == 0)
                {
                    step = Math.Sign(diff);
                }
                _scroll.AutoScrollPosition =
                    new Point(0, current + step);
            };
            Application.AddMessageFilter(this);

            foreach (var g in ParseGroups(root))
            {
                AddGroup(g, byKey, selectLabels);
            }
            LayoutAll();
            ResumeLayout(true);

            // Text fields apply shortly after typing
            // stops (applying per keystroke would spam
            // the page), or immediately on focus-out.
            _textTimer.Interval = 600;
            _textTimer.Tick += (s, e) =>
            {
                _textTimer.Stop();
                var row = _pendingTextRow;
                _pendingTextRow = null;
                if (row != null) ApplyRow(row);
            };
            _enabledBox.CheckedChanged += (s, e) =>
            {
                if (_suppressApply) return;
                _config["enabled"] = _enabledBox.Checked;
                SendPayload(
                    new Dictionary<string, object>
                    {
                        { "enabled", _enabledBox.Checked },
                    });
            };
        }

        // --------------------------------------------------
        // meta parsing (JavaScriptSerializer shapes:
        // objects -> Dictionary, arrays -> ArrayList)
        // --------------------------------------------------
        private static List<Dictionary<string, object>>
            ParseSettings(Dictionary<string, object> root)
        {
            var list = new List<Dictionary<string, object>>();
            var arr = root["settings"] as
                System.Collections.IEnumerable;
            if (arr != null)
            {
                foreach (var item in arr)
                {
                    list.Add((Dictionary<string, object>)item);
                }
            }
            return list;
        }

        private static Dictionary<string,
            Dictionary<string, string>> ParseSelectLabels(
                Dictionary<string, object> root)
        {
            var result = new Dictionary<string,
                Dictionary<string, string>>();
            object raw;
            if (!root.TryGetValue("selectLabels", out raw))
            {
                return result;
            }
            var outer = raw as Dictionary<string, object>;
            if (outer == null) return result;
            foreach (var kv in outer)
            {
                var inner = new Dictionary<string, string>();
                var dict = kv.Value as Dictionary<string, object>;
                if (dict != null)
                {
                    foreach (var iv in dict)
                    {
                        inner[iv.Key] = Convert.ToString(iv.Value);
                    }
                }
                result[kv.Key] = inner;
            }
            return result;
        }

        private sealed class GroupDef
        {
            public string Title;
            public readonly List<Dictionary<string, object>>
                Items = new List<Dictionary<string, object>>();
        }

        private static List<GroupDef> ParseGroups(
            Dictionary<string, object> root)
        {
            var defs = new List<GroupDef>();
            var arr = root["groups"] as
                System.Collections.IEnumerable;
            if (arr == null) return defs;
            foreach (var g in arr)
            {
                var gd = (Dictionary<string, object>)g;
                var def = new GroupDef
                {
                    Title = Convert.ToString(gd["title"]),
                };
                var items = gd["items"] as
                    System.Collections.IEnumerable;
                if (items != null)
                {
                    foreach (var it in items)
                    {
                        def.Items.Add(
                            (Dictionary<string, object>)it);
                    }
                }
                defs.Add(def);
            }
            return defs;
        }

        // --------------------------------------------------
        // construction
        // --------------------------------------------------
        private static Button MakeButton(
            string text, int w, bool accent)
        {
            var button = new Button
            {
                Text = text,
                Width = w,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = accent ? Accent : Field,
                ForeColor = Color.White,
            };
            // The flat border is drawn as a full
            // rectangle and is NOT clipped by the
            // rounded region, leaving a white
            // rectangular outline around the rounded
            // fill. No border: the fill alone is the
            // button.
            button.FlatAppearance.BorderSize = 0;
            // Re-apply on every resize: the region is in
            // device pixels, so the DPI scaling applied
            // when the dialog is shown would otherwise
            // leave a stale, smaller region clipping the
            // button (the search box survived because it
            // already re-applied on SizeChanged).
            button.SizeChanged +=
                (s, e) => SetRegion(button, 8, 8, 8, 8);
            SetRegion(button, 8, 8, 8, 8);
            return button;
        }

        private void AddGroup(
            GroupDef def,
            Dictionary<string, Dictionary<string, object>> byKey,
            Dictionary<string, Dictionary<string, string>>
                selectLabels)
        {
            var group = new Group();
            var header = new Panel
            {
                Height = 36,
                BackColor = Card,
                Cursor = Cursors.Hand,
            };
            var title = new Label
            {
                Text = def.Title,
                AutoSize = true,
                ForeColor = Color.White,
                Font = new Font(Font, FontStyle.Bold),
                Location = new Point(12, 10),
                Cursor = Cursors.Hand,
            };
            var arrow = new Label
            {
                Text = "▼",
                AutoSize = true,
                ForeColor = Accent,
                Location = new Point(560, 10),
                Cursor = Cursors.Hand,
            };
            header.Controls.Add(title);
            header.Controls.Add(arrow);
            group.Header = header;
            group.Arrow = arrow;
            EventHandler toggle = (s, e) =>
            {
                group.Expanded = !group.Expanded;
                LayoutAll();
            };
            header.Click += toggle;
            title.Click += toggle;
            arrow.Click += toggle;
            _container.Controls.Add(header);

            var body = new Panel { BackColor = Card };
            group.Body = body;
            _container.Controls.Add(body);

            var lastByIndent = new Dictionary<int, Row>();
            foreach (var item in def.Items)
            {
                string key = Convert.ToString(item["key"]);
                Dictionary<string, object> m;
                if (!byKey.TryGetValue(key, out m)) continue;
                object ind;
                int indent = item.TryGetValue("indent", out ind)
                    ? Convert.ToInt32(ind) : 0;
                Dictionary<string, string> labels;
                selectLabels.TryGetValue(key, out labels);
                var row = MakeRow(m, indent, labels);
                Row parent;
                if (indent > 0 && lastByIndent.TryGetValue(
                        indent - 1, out parent))
                {
                    row.Parent = parent;
                }
                lastByIndent[indent] = row;
                group.Rows.Add(row);
                _rows.Add(row);
                body.Controls.Add(row.Panel);
            }
            _groups.Add(group);
        }

        private Row MakeRow(
            Dictionary<string, object> m, int indent,
            Dictionary<string, string> selectLabels)
        {
            string key = Convert.ToString(m["key"]);
            string label = Convert.ToString(m["label"]);
            string type = Convert.ToString(m["type"]);
            object ml;
            bool multiline =
                m.TryGetValue("multiline", out ml) &&
                ml is bool && (bool)ml;
            int height = type == "bool" ? 26
                : multiline ? 80 : 30;
            var row = new Row
            {
                Key = key,
                Type = type,
                LabelText = label,
                Panel = new Panel
                {
                    Height = height,
                    BackColor = Card,
                },
            };
            object def;
            row.Panel.Tag =
                m.TryGetValue("default", out def) ? def : null;
            int x = 14 + indent * 22;
            if (type == "bool")
            {
                var box = new AccentCheckBox
                {
                    Text = label,
                    AutoSize = true,
                    ForeColor = Color.White,
                    Location = new Point(x, 3),
                    TabStop = false,
                };
                // Sub-options follow their parent toggle,
                // like the official options page.
                box.CheckedChanged += (s, e) =>
                {
                    LayoutAll();
                    ApplyRow(row);
                };
                row.Editor = box;
                row.Panel.Controls.Add(box);
            }
            else
            {
                var lab = new Label
                {
                    Text = label,
                    AutoSize = true,
                    ForeColor = Color.White,
                    Location = new Point(x, 7),
                };
                row.Panel.Controls.Add(lab);
                if (type == "enum")
                {
                    var box = new SelectBox
                    {
                        Width = 196,
                        Height = 24,
                        Location = new Point(386, 3),
                    };
                    box.ValueChanged +=
                        (s, e) => ApplyRow(row);
                    if (key ==
                        "showPremiumReplyFollowersCountAmount")
                    {
                        box.ValueChanged +=
                            (s, e) => RefreshAmountLabel();
                    }
                    var options = m["options"] as
                        System.Collections.IEnumerable;
                    if (options != null)
                    {
                        foreach (var o in options)
                        {
                            string v = Convert.ToString(o);
                            string lab2;
                            if (selectLabels == null ||
                                !selectLabels.TryGetValue(
                                    v, out lab2))
                            {
                                lab2 = v;
                            }
                            box.Items.Add(new SelectItem
                            {
                                Value = v,
                                Label = lab2,
                            });
                        }
                    }
                    row.Editor = box;
                    row.Panel.Controls.Add(box);
                }
                else
                {
                    var text = new TextBox
                    {
                        BackColor = Field,
                        ForeColor = Color.White,
                        BorderStyle = BorderStyle.None,
                        Multiline = multiline,
                        TabStop = false,
                        ScrollBars = multiline
                            ? ScrollBars.Vertical
                            : ScrollBars.None,
                    };
                    if (multiline)
                    {
                        // Dark scrollbar, like the
                        // groups area.
                        text.HandleCreated += (s, e) =>
                        {
                            try
                            {
                                SetWindowTheme(
                                    text.Handle,
                                    "DarkMode_Explorer",
                                    null);
                            }
                            catch { /* cosmetic */ }
                        };
                    }
                    text.TextChanged += (s, e) =>
                    {
                        if (_suppressApply) return;
                        _pendingTextRow = row;
                        _textTimer.Stop();
                        _textTimer.Start();
                    };
                    text.Leave += (s, e) =>
                    {
                        if (_pendingTextRow == row)
                        {
                            _textTimer.Stop();
                            _pendingTextRow = null;
                            ApplyRow(row);
                        }
                    };
                    row.Editor = text;
                    var textWrap = WrapField(
                        text, 196, multiline ? 70 : 23, 3);
                    textWrap.Location =
                        new Point(386, 3);
                    row.Panel.Controls.Add(textWrap);
                }
            }
            return row;
        }

        // --------------------------------------------------
        // layout + search filter
        // --------------------------------------------------
        // A row is shown when it matches the search and,
        // for sub-options, every bool parent above it is
        // on (the official page hides sub-options of a
        // disabled parent). While searching, matching
        // rows show regardless of parents.
        private bool IsRowShown(Row row, bool searching)
        {
            if (!row.Match) return false;
            if (searching) return true;
            var p = row.Parent;
            while (p != null)
            {
                if (p.Type == "bool")
                {
                    var box = p.Editor as CheckBox;
                    if (box != null && !box.Checked)
                    {
                        return false;
                    }
                }
                p = p.Parent;
            }
            return true;
        }

        private void LayoutAll()
        {
            bool searching = _search.Text.Trim().Length > 0;
            int width = _container.Width;
            int y = 6;
            foreach (var group in _groups)
            {
                bool any = false;
                foreach (var row in group.Rows)
                {
                    if (IsRowShown(row, searching))
                    {
                        any = true; break;
                    }
                }
                group.Header.Visible = any;
                if (!any) { group.Body.Visible = false; continue; }
                group.Header.SetBounds(6, y, width - 12, 36);
                SetRegion(group.Header, 10, 10, 0, 0);
                group.Arrow.Location =
                    new Point(width - 44, 10);
                y += 40;
                bool expanded = searching || group.Expanded;
                group.Arrow.Text = expanded ? "▼" : "▶";
                group.Body.Visible = expanded;
                if (expanded)
                {
                    int ry = 2;
                    foreach (var row in group.Rows)
                    {
                        bool shown =
                            IsRowShown(row, searching);
                        row.Panel.Visible = shown;
                        if (!shown) continue;
                        row.Panel.SetBounds(
                            0, ry, width - 12,
                            row.Panel.Height);
                        ry += row.Panel.Height + 2;
                    }
                    group.Body.SetBounds(
                        6, y, width - 12, ry + 2);
                    SetRegion(group.Body, 0, 0, 10, 10);
                    y += ry + 12;
                }
            }
            _container.Height = y + 6;
            // Pin the scrollable range explicitly; relying
            // on the child bounds alone left the last group
            // unreachable.
            _scroll.AutoScrollMinSize = new Size(0, y + 6);
        }

        private void ApplyFilter()
        {
            string q = _search.Text.Trim();
            foreach (var row in _rows)
            {
                row.Match = q.Length == 0 ||
                    row.LabelText.IndexOf(
                        q, StringComparison.OrdinalIgnoreCase
                    ) >= 0;
            }
            LayoutAll();
        }

        // --------------------------------------------------
        // values in / changes out
        // --------------------------------------------------
        // Re-colors the group arrows after an
        // accent change.
        public void ApplyAccent()
        {
            foreach (var group in _groups)
            {
                if (group.Arrow != null)
                {
                    group.Arrow.ForeColor = Accent;
                }
            }
        }

        // Re-texts this form in the new
        // Loc.Current language, and re-applies
        // the search box's cue text (which is
        // not a control Text). The CPT item
        // labels come from the CPT metadata and
        // are not keys, so they stay as they
        // are.
        public void Relocalize(string oldLang)
        {
            Loc.RelocalizeTree(this, oldLang);
            try
            {
                SendMessage(_search.Handle,
                    0x1501, IntPtr.Zero,
                    Loc.T("設定を検索"));
            }
            catch { /* best-effort */ }
        }

        public void SetConfig(
            Dictionary<string, object> config)
        {
            _config = config ??
                      new Dictionary<string, object>();
            bool prevSuppress = _suppressApply;
            _suppressApply = true;
            try
            {
                if (_search.Text.Length > 0)
                {
                    _search.Text = "";
                }
                _filterTimer.Stop();
                var stored = StoredSettings();
                _enabledBox.Checked = CurrentEnabled();
                foreach (var row in _rows)
                {
                    object current;
                    if (!stored.TryGetValue(
                            row.Key, out current))
                    {
                        // Fall back to the CPT default
                        // captured in the row's Tag at
                        // build time.
                        current = row.Panel.Tag;
                    }
                    row.Current = current;
                    PushValue(row, current);
                }
            }
            finally
            {
                // Restore (not just clear): an
                // exception above must not leave
                // live-apply suppressed forever,
                // and a nested call must not clear
                // an outer call's suppression.
                _suppressApply = prevSuppress;
            }
            LayoutAll();
            _wheelTarget = -1;
            _wheelTimer.Stop();
            _scroll.AutoScrollPosition = new Point(0, 0);
            RefreshAmountLabel();
        }

        // The whole CPT config as held here
        // (settings + enabled + anything else the
        // page sent), for the preferences window's
        // all-settings backup. Edits apply live, so
        // this is always current.
        public Dictionary<string, object> GetConfig()
        {
            return _config ??
                new Dictionary<string, object>();
        }

        // Push a backed-up config (see GetConfig)
        // into the editors and out to the page,
        // diffing against the page's current
        // values like an import does.
        public void ApplyImportedConfig(
            Dictionary<string, object> config)
        {
            if (config == null) return;
            object settingsObj;
            var settings =
                config.TryGetValue("settings",
                    out settingsObj)
                    ? settingsObj as
                        Dictionary<string, object>
                    : null;
            bool prevSuppress = _suppressApply;
            _suppressApply = true;
            try
            {
                _importedExtras.Clear();
                if (settings != null)
                {
                    var known = new HashSet<string>();
                    foreach (var row in _rows)
                    {
                        known.Add(row.Key);
                    }
                    foreach (var kv in settings)
                    {
                        if (known.Contains(kv.Key))
                        {
                            foreach (var row in _rows)
                            {
                                if (row.Key == kv.Key)
                                {
                                    PushValue(
                                        row, kv.Value);
                                }
                            }
                        }
                        else
                        {
                            _importedExtras[kv.Key] =
                                kv.Value;
                        }
                    }
                }
                object enabledObj;
                if (config.TryGetValue("enabled",
                        out enabledObj) &&
                    enabledObj is bool)
                {
                    _enabledBox.Checked =
                        (bool)enabledObj;
                }
            }
            finally
            {
                _suppressApply = prevSuppress;
            }
            RefreshAmountLabel();
            LayoutAll();
            ApplyAllDiffs();
        }

        // The official label for the followers-count
        // toggle contains a $AMOUNT$ placeholder that the
        // options page fills with the selected amount.
        private void RefreshAmountLabel()
        {
            Row countRow = null, amountRow = null;
            foreach (var row in _rows)
            {
                if (row.Key ==
                    "showPremiumReplyFollowersCount")
                {
                    countRow = row;
                }
                if (row.Key ==
                    "showPremiumReplyFollowersCountAmount")
                {
                    amountRow = row;
                }
            }
            if (countRow == null || amountRow == null ||
                !countRow.LabelText.Contains("$AMOUNT$"))
            {
                return;
            }
            string amount = "";
            var selBox = amountRow.Editor as SelectBox;
            if (selBox != null &&
                selBox.CurrentLabel != null)
            {
                amount = selBox.CurrentLabel;
            }
            var box = countRow.Editor as CheckBox;
            if (box != null)
            {
                box.Text = countRow.LabelText.Replace(
                    "$AMOUNT$", amount);
            }
        }

        private Dictionary<string, object> StoredSettings()
        {
            if (_config == null)
            {
                _config =
                    new Dictionary<string, object>();
            }
            object s;
            var stored = _config.TryGetValue(
                    "settings", out s)
                ? s as Dictionary<string, object>
                : null;
            if (stored == null)
            {
                // Write the new dictionary back:
                // callers mutate the result
                // (StoredSettings()[key] = value),
                // so returning a detached one
                // silently dropped every edit
                // when the config had no usable
                // "settings" object yet.
                stored =
                    new Dictionary<string, object>();
                _config["settings"] = stored;
            }
            return stored;
        }

        private bool CurrentEnabled()
        {
            object v;
            if (_config.TryGetValue("enabled", out v) &&
                v is bool)
            {
                return (bool)v;
            }
            return true;
        }

        private static void PushValue(Row row, object value)
        {
            if (row.Type == "bool")
            {
                ((CheckBox)row.Editor).Checked =
                    value is bool && (bool)value;
            }
            else if (row.Type == "enum")
            {
                ((SelectBox)row.Editor).SetValue(
                    Convert.ToString(value));
            }
            else
            {
                ((TextBox)row.Editor).Text =
                    Convert.ToString(value);
            }
        }

        private static object ReadEditor(Row row)
        {
            if (row.Type == "bool")
            {
                return ((CheckBox)row.Editor).Checked;
            }
            if (row.Type == "enum")
            {
                var value = ((SelectBox)row.Editor)
                    .Value;
                return value ?? "";
            }
            return ((TextBox)row.Editor).Text;
        }

        private static bool ValuesEqual(object a, object b)
        {
            if (a is bool && b is bool)
            {
                return (bool)a == (bool)b;
            }
            return string.Equals(
                Convert.ToString(a),
                Convert.ToString(b),
                StringComparison.Ordinal);
        }

        // Minimal JSON pretty-printer (2-space indent),
        // matching the official export's formatting.
        // JavaScriptSerializer only emits minified JSON.
        private static string PrettyJson(string json)
        {
            var sb = new StringBuilder();
            int indent = 0;
            bool inString = false, escaped = false;
            foreach (char c in json)
            {
                if (inString)
                {
                    sb.Append(c);
                    if (escaped)
                    {
                        escaped = false;
                    }
                    else if (c == '\\')
                    {
                        escaped = true;
                    }
                    else if (c == '"')
                    {
                        inString = false;
                    }
                    continue;
                }
                switch (c)
                {
                    case '"':
                        inString = true;
                        sb.Append(c);
                        break;
                    case '{':
                    case '[':
                        sb.Append(c);
                        indent++;
                        sb.Append('\n');
                        sb.Append(
                            new string(' ', indent * 2));
                        break;
                    case '}':
                    case ']':
                        indent--;
                        sb.Append('\n');
                        sb.Append(
                            new string(' ', indent * 2));
                        sb.Append(c);
                        break;
                    case ',':
                        sb.Append(c);
                        sb.Append('\n');
                        sb.Append(
                            new string(' ', indent * 2));
                        break;
                    case ':':
                        sb.Append(": ");
                        break;
                    default:
                        if (!char.IsWhiteSpace(c))
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            return sb.ToString();
        }

        // Export in the official CPT envelope format, so
        // the file can also be imported by the browser
        // extension itself.
        private const string DefaultPresetName =
            "デフォルト";
        private const string AuthorPresetName =
            "@ruka9dx";

        private Dictionary<string, object>
            LoadUserPresets()
        {
            try
            {
                if (string.IsNullOrEmpty(
                        _presetDir))
                {
                    return new Dictionary<
                        string, object>();
                }
                string path = Path.Combine(
                    _presetDir, "cpt-presets.json");
                if (!File.Exists(path))
                {
                    return new Dictionary<
                        string, object>();
                }
                return new JavaScriptSerializer()
                    .Deserialize<Dictionary<
                        string, object>>(
                        File.ReadAllText(path)) ??
                    new Dictionary<string, object>();
            }
            catch
            {
                return new Dictionary<
                    string, object>();
            }
        }

        private void SaveUserPresets(
            Dictionary<string, object> presets)
        {
            if (string.IsNullOrEmpty(_presetDir))
            {
                return;
            }
            Directory.CreateDirectory(_presetDir);
            File.WriteAllText(
                Path.Combine(_presetDir,
                    "cpt-presets.json"),
                PrettyJson(new JavaScriptSerializer()
                    .Serialize(presets)),
                new UTF8Encoding(false));
        }

        private void RefreshPresetList()
        {
            string current = _presetBox.Text;
            _presetBox.Items.Clear();
            _presetBox.Items.Add(Loc.T(
                DefaultPresetName));
            _presetBox.Items.Add(AuthorPresetName);
            foreach (var name in
                LoadUserPresets().Keys)
            {
                _presetBox.Items.Add(name);
            }
            _presetBox.Text =
                string.IsNullOrEmpty(current)
                    ? Loc.T(DefaultPresetName)
                    : current;
            UpdatePresetButtons();
        }

        private void UpdatePresetButtons()
        {
            if (_presetDeleteBtn == null) return;
            string name = _presetBox.Text.Trim();
            _presetDeleteBtn.Enabled =
                name.Length > 0 &&
                name != Loc.T(DefaultPresetName) &&
                name != AuthorPresetName &&
                LoadUserPresets()
                    .ContainsKey(name);
        }

        private Dictionary<string, object>
            DefaultSettings()
        {
            var settings =
                new Dictionary<string, object>();
            foreach (var row in _rows)
            {
                settings[row.Key] = row.Panel.Tag;
            }
            return settings;
        }

        private void ApplyPreset()
        {
            string name = _presetBox.Text.Trim();
            var settings = DefaultSettings();
            if (name == AuthorPresetName)
            {
                try
                {
                    var asm = typeof(SettingsForm)
                        .Assembly;
                    using (var stream = asm
                        .GetManifestResourceStream(
                            "cpt-preset-ruka9dx" +
                            ".json"))
                    using (var reader =
                        new StreamReader(stream))
                    {
                        var preset =
                            new JavaScriptSerializer()
                            .Deserialize<Dictionary<
                                string, object>>(
                                reader.ReadToEnd());
                        foreach (var kv in preset)
                        {
                            settings[kv.Key] =
                                kv.Value;
                        }
                    }
                }
                catch { /* defaults stand */ }
            }
            else if (name !=
                Loc.T(DefaultPresetName))
            {
                object presetObj;
                if (!LoadUserPresets()
                        .TryGetValue(name,
                            out presetObj) ||
                    !(presetObj is Dictionary<
                        string, object> preset))
                {
                    MessageBox.Show(
                        this,
                        Loc.T("そのプリセットは" +
                            "ありません。"),
                        Loc.T("プリセット"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
                foreach (var kv in preset)
                {
                    settings[kv.Key] = kv.Value;
                }
            }
            ApplyImportedConfig(
                new Dictionary<string, object>
                {
                    { "settings", settings },
                    { "enabled", true },
                });
        }

        private void SavePreset()
        {
            string name = _presetBox.Text.Trim();
            if (name.Length == 0 ||
                name == Loc.T(DefaultPresetName) ||
                name == AuthorPresetName)
            {
                MessageBox.Show(
                    this,
                    Loc.T("プリセット名を入力" +
                        "してください（組み込みの" +
                        "名前は使えません）。"),
                    Loc.T("プリセット"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }
            var settings =
                new SortedDictionary<string, object>();
            foreach (var row in _rows)
            {
                settings[row.Key] =
                    ReadEditor(row);
            }
            var presets = LoadUserPresets();
            presets[name] = settings;
            try
            {
                SaveUserPresets(presets);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this, ex.Message,
                    Loc.T("プリセット"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }
            RefreshPresetList();
            _presetBox.Text = name;
        }

        private void DeletePreset()
        {
            string name = _presetBox.Text.Trim();
            var presets = LoadUserPresets();
            if (!presets.ContainsKey(name))
            {
                return;
            }
            if (MessageBox.Show(
                    this,
                    string.Format(Loc.T(
                        "プリセット「{0}」を" +
                        "削除しますか？"), name),
                    Loc.T("プリセット"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) !=
                DialogResult.Yes)
            {
                return;
            }
            presets.Remove(name);
            try
            {
                SaveUserPresets(presets);
            }
            catch { /* list refresh shows it */ }
            _presetBox.Text = "";
            RefreshPresetList();
        }

        private void ExportSettings()
        {
            var settings =
                new SortedDictionary<string, object>();
            object storedObj;
            if (_config.TryGetValue("settings", out storedObj) &&
                storedObj is Dictionary<string, object>
                    stored)
            {
                foreach (var kv in stored)
                {
                    settings[kv.Key] = kv.Value;
                }
            }
            foreach (var kv in _importedExtras)
            {
                settings[kv.Key] = kv.Value;
            }
            // Match the official export: it contains
            // only the keys stored in the browser, i.e.
            // settings that were actually changed at
            // some point. Untouched settings stay out,
            // even when their effective value differs
            // from the built-in default merge here.
            foreach (var row in _rows)
            {
                object value = ReadEditor(row);
                if (!ValuesEqual(value, row.Current))
                {
                    settings[row.Key] = value;
                }
            }
            var envelope = new Dictionary<string, object>
            {
                { "extensionId",
                    "control-panel-for-twitter" },
                { "schemaVersion", 1 },
                { "settings", settings },
                { "version", "4.99.8" },
            };
            using (var dialog = new SaveFileDialog
            {
                Filter = Loc.T("JSON ファイル (*.json)|*.json"),
                FileName =
                    "control-panel-for-twitter" +
                    "-v4.99.8-settings.json",
                Title = Loc.T("設定をエクスポート"),
            })
            {
                if (dialog.ShowDialog(this) !=
                    DialogResult.OK)
                {
                    return;
                }
                try
                {
                    var serializer =
                        new JavaScriptSerializer();
                    File.WriteAllText(
                        dialog.FileName,
                        PrettyJson(
                            serializer.Serialize(envelope)),
                        new UTF8Encoding(false));
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        this, ex.Message, Loc.T("エクスポート失敗"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }
        }

        // Accepts the official envelope, a {"settings":
        // ...} object, or a bare settings object. Values
        // go into the editors only; OK applies them.
        private void ImportSettings()
        {
            string text;
            using (var dialog = new OpenFileDialog
            {
                Filter = Loc.T("JSON ファイル (*.json)|*.json"),
                Title = Loc.T("設定をインポート"),
            })
            {
                if (dialog.ShowDialog(this) !=
                    DialogResult.OK)
                {
                    return;
                }
                try
                {
                    text = File.ReadAllText(
                        dialog.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        this, ex.Message, Loc.T("インポート失敗"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
            }
            try
            {
                var serializer = new JavaScriptSerializer();
                var root = serializer.Deserialize<
                    Dictionary<string, object>>(text);
                Dictionary<string, object> settings = root;
                object inner;
                if (root.TryGetValue("settings", out inner) &&
                    inner is Dictionary<string, object>
                        innerDict)
                {
                    settings = innerDict;
                }
                var known = new HashSet<string>();
                foreach (var row in _rows)
                {
                    known.Add(row.Key);
                }
                _importedExtras.Clear();
                int applied = 0;
                bool prevSuppress = _suppressApply;
                _suppressApply = true;
                try
                {
                    foreach (var kv in settings)
                    {
                        if (known.Contains(kv.Key))
                        {
                            foreach (var row in _rows)
                            {
                                if (row.Key == kv.Key)
                                {
                                    PushValue(
                                        row, kv.Value);
                                    applied++;
                                }
                            }
                        }
                        else
                        {
                            _importedExtras[kv.Key] =
                                kv.Value;
                        }
                    }
                }
                finally
                {
                    _suppressApply = prevSuppress;
                }
                RefreshAmountLabel();
                LayoutAll();
                ApplyAllDiffs();
                MessageBox.Show(
                    this,
                    string.Format(Loc.T(
                        "{0}件の設定を読み込んで" +
                        "反映しました。"), applied),
                    Loc.T("インポート"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this, ex.Message, Loc.T("インポート失敗"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private void SendPayload(
            Dictionary<string, object> payload)
        {
            if (payload.Count == 0 || ApplyConfig == null)
            {
                return;
            }
            ApplyConfig(
                new JavaScriptSerializer()
                    .Serialize(payload));
        }

        // Send one setting's new value to the page and
        // record it as the current value.
        private void ApplyRow(Row row)
        {
            if (_suppressApply) return;
            object value = ReadEditor(row);
            if (ValuesEqual(value, row.Current)) return;
            row.Current = value;
            StoredSettings()[row.Key] = value;
            SendPayload(
                new Dictionary<string, object>
                {
                    {
                        "settings",
                        new Dictionary<string, object>
                        {
                            { row.Key, value },
                        }
                    },
                });
        }

        // Batch-apply everything that differs from the
        // page's current values (used after an import).
        private void ApplyAllDiffs()
        {
            var changedSettings =
                new Dictionary<string, object>();
            foreach (var kv in _importedExtras)
            {
                changedSettings[kv.Key] = kv.Value;
                StoredSettings()[kv.Key] = kv.Value;
            }
            _importedExtras.Clear();
            foreach (var row in _rows)
            {
                object newVal = ReadEditor(row);
                if (!ValuesEqual(newVal, row.Current))
                {
                    changedSettings[row.Key] = newVal;
                    row.Current = newVal;
                    StoredSettings()[row.Key] = newVal;
                }
            }
            var changed = new Dictionary<string, object>();
            if (changedSettings.Count > 0)
            {
                changed["settings"] = changedSettings;
            }
            if (_enabledBox.Checked != CurrentEnabled())
            {
                changed["enabled"] = _enabledBox.Checked;
                _config["enabled"] = _enabledBox.Checked;
            }
            SendPayload(changed);
        }
    }
}
