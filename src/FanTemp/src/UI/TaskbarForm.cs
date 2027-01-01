using FanTemp.src.Core;
using FanTemp.src.UI.Helpers;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using static FanTemp.src.UI.Helpers.NativeMethods;

namespace FanTemp
{
    public class TaskbarForm : Form
    {
        private readonly Settings _cfg;
        private readonly UIController _ui;
        private readonly MainForm _mainForm;
        private readonly System.Windows.Forms.Timer _timer = new();

        // ★★★ 双助手架构 ★★★
        private readonly TaskbarWinHelper _winHelper;
        private readonly TaskbarBizHelper _bizHelper;
        
        private HorizontalLayout _layout;
        private List<Column>? _cols;
        private ContextMenuStrip? _currentMenu;
        private long _nextHandleSearch;
        private bool _valuesRefreshed;
        private int? _lastLayoutSignature;
        private readonly TaskbarTooltipHelper _tooltipHelper;
        
        // 公开属性
        public string TargetDevice { get; private set; } = "";

        // 判断菜单是否打开
        public bool IsMenuOpen => _currentMenu != null && !_currentMenu.IsDisposed && _currentMenu.Visible;
        
        private const int WM_RBUTTONDOWN = 0x0204;
        private const int WM_RBUTTONUP = 0x0205;
        private const int WM_LBUTTONDBLCLK = 0x0203;

        public TaskbarForm(Settings cfg, UIController ui, MainForm mainForm)
        {
            _cfg = cfg;
            _ui = ui;
            _mainForm = mainForm;
            TargetDevice = _cfg.TaskbarMonitorDevice;

            // 初始化组件
            _winHelper = new TaskbarWinHelper(this);
            _bizHelper = new TaskbarBizHelper(this, _cfg, _winHelper);

            // 窗体属性
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            ControlBox = false;
            TopMost = false;
            DoubleBuffered = true;

            _layout = new HorizontalLayout(ThemeManager.Current, 300, LayoutMode.Taskbar, _cfg);
            _timer.Interval = Math.Max(_cfg.RefreshMs, 60);
            _timer.Tick += (_, __) => Tick();
            _timer.Start();

            // 鼠标悬浮提示初始化
            _tooltipHelper = new TaskbarTooltipHelper(this, _cfg, _ui);

            Tick(force: true);
        }

        public void ReloadLayout()
        {
            _layout = new HorizontalLayout(ThemeManager.Current, 300, LayoutMode.Taskbar, _cfg);
            _timer.Interval = Math.Max(_cfg.RefreshMs, 60);
            _tooltipHelper.ReloadMode();
            Tick(force: true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _winHelper?.RestoreTaskbar();
                _timer.Stop();
                _timer.Dispose();
                _currentMenu?.Dispose();
                _tooltipHelper?.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void WndProc(ref Message m)
        {
            // [Fix] 兼容性修复：在 Win11 25H2 + StartAllBack 环境下，
            // 右键事件会穿透到原生任务栏。
            // 因此不再区分系统版本，统一拦截右键按下和抬起消息。
            if (m.Msg == WM_RBUTTONDOWN)
            {
                return; // 吞掉按下事件，防止穿透
            }

            if (m.Msg == WM_RBUTTONUP)
            {
                this.BeginInvoke(new Action(ShowContextMenu));
                return; 
            }

            // [Fix] 强制拦截双击事件
            // 当悬浮窗(Tooltip)显示时，WinForms 的标准双击事件可能因为焦点/激活状态的微妙变化而失效。
            // 这里直接在消息层处理 WM_LBUTTONDBLCLK，确保双击动作始终能被触发。
            if (m.Msg == WM_LBUTTONDBLCLK)
            {
                _bizHelper.HandleDoubleClick(_mainForm, _ui);
                return;
            }

            base.WndProc(ref m);
        }

        private void ShowContextMenu()
        {
            if (_currentMenu != null)
            {
                _currentMenu.Dispose();
                _currentMenu = null;
            }

            _currentMenu = MenuManager.Build(_mainForm, _cfg, _ui, "Taskbar");
            
            TaskbarWinHelper.ActivateWindow(this.Handle);
            _currentMenu.Show(Cursor.Position);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right)
            {
                ShowContextMenu();
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left)
            {
                _bizHelper.HandleDoubleClick(_mainForm, _ui);
            }
        }

        private void Tick(bool force = false)
        {
            long now = Stopwatch.GetTimestamp();
            if (!_bizHelper.IsTaskbarValid() && now >= _nextHandleSearch)
            {
                _nextHandleSearch = now + 2 * Stopwatch.Frequency;
                _bizHelper.AttachToTaskbar();
                force |= _bizHelper.IsTaskbarValid();
            }

            var previousSize = _bizHelper.Rect.Size;
            _bizHelper.UpdateTaskbarRect();
            force |= previousSize != _bizHelper.Rect.Size;
            _bizHelper.RefreshShell(now, force);

            // 采样完成时已经刷新。未收到通知时仍检查插件、列重建等变化。
            if (force) _lastLayoutSignature = null;
            if (force || !_valuesRefreshed || !ReferenceEquals(_cols, _ui.GetTaskbarColumns()))
                UpdateColumns();
            _valuesRefreshed = false;
            if (_cols == null || _cols.Count == 0) return;
            _bizHelper.UpdatePlacement(Width);
            _tooltipHelper.UpdateContent();
        }

        internal void RefreshValues()
        {
            var previousSize = Size;
            UpdateColumns();
            _valuesRefreshed = true;
            if (Size != previousSize) _bizHelper.UpdatePlacement(Width);
        }

        private void UpdateColumns()
        {
            var next = _ui.GetTaskbarColumns();
            if (next == null || next.Count == 0) return;
            int signature = _layout.GetLayoutSignature(next);
            if (ReferenceEquals(_cols, next) && signature == _lastLayoutSignature) return;
            _cols = next;
            _lastLayoutSignature = signature;
            if (_bizHelper.IsVertical())
                _bizHelper.BuildVerticalLayout(_cols);
            else
            {
                _layout.Build(_cols, _bizHelper.Height);
                Width = _layout.PanelWidth;
                Height = _bizHelper.Height;
            }
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(_bizHelper.TransparentKey);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // ★ 调试验证用：如果消失时出现了一个红块，说明 OnPaint 被调用但 _cols 为空
            // e.Graphics.FillRectangle(Brushes.Red, 0, 0, 20, 20); 

            if (_cols == null) return;
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            TaskbarRenderer.Render(g, _cols, _bizHelper.LastIsLightTheme);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW;
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE (防止点击激活窗口，避免抢占焦点)
                if (_cfg != null && _cfg.TaskbarClickThrough)
                {
                    cp.ExStyle |= WS_EX_TRANSPARENT;
                }
                return cp;
            }
        }
    }
}
