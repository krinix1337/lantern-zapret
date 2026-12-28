using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;

namespace ZapretStudio
{
    class LogPage : Page
    {
        public override string Title { get { return Loc.T("log.title"); } }
        public override string Subtitle { get { return Loc.T("log.sub"); } }

        readonly MainWindow _win;

        // ---- Виртуализированный список ----
        // Раньше строки жили в StackPanel: тысячи визуальных элементов тормозили
        // интерфейс. ListBox + VirtualizingStackPanel создаёт контейнеры только
        // для видимых строк.
        ListBox _list;
        readonly List<LogRow> _rows = new List<LogRow>();
        TextBox _search;
        TextBlock _searchPlaceholder;
        Button _searchClearBtn;
        bool _paused, _autoscroll = true;
        Sev? _levelFilter;
        Border _filterContainer;
        System.Windows.Controls.Primitives.UniformGrid _filterBar;
        Border _statusPillHost;
        Button _pauseBtn, _scrollBtn;
        readonly Dictionary<int, TextBlock> _filterCountLabels = new Dictionary<int, TextBlock>();
        readonly Dictionary<int, Action> _filterRepaint = new Dictionary<int, Action>();
        static int FilterKey(Sev? level) { return level.HasValue ? (int)level.Value : -1; }
        Grid _topBarHost;
        Grid _subBarHost;
        UIElement _searchBoxEl;
        UIElement _controlsEl;
        UIElement _toolsEl;

        // Строка журнала: готовые к биндингу значения (VM).
        // ВАЖНО: только свойства — WPF Binding не привязывается к полям
        // (тихо даёт пустые значения, строки схлопываются в нулевую высоту).
        class LogRow
        {
            public DateTime Time { get; set; }
            public Sev Level { get; set; }
            public string Text { get; set; }
            public string TimeText { get; set; }
            public string LevelText { get; set; }
            public Brush LevelBrush { get; set; }   // замороженная кисть уровня
            public Brush RowBg { get; set; }        // замороженный фон полосы слева
            public Brush RowBorder { get; set; }    // замороженная обводка полосы слева
        }

        public LogPage(MainWindow win)
        {
            _win = win;
            _statusPillHost = new Border { VerticalAlignment = VerticalAlignment.Center };
            HeaderActionSlot.Content = _statusPillHost;
            BuildToolbar();
            BuildFilterBar();
            BuildList();
            var card = new Border
            {
                Child = _list,
                Background = Theme.BrBgDeep,
                CornerRadius = Theme.R10,
                BorderBrush = Theme.BrStroke,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, Theme.Dense(6), 0, 0),
                SnapsToDevicePixels = true,
                UseLayoutRounding = true
            };
            card.SizeChanged += (s, e) =>
            {
                double w = Math.Max(0, _list.ActualWidth);
                double h = Math.Max(0, _list.ActualHeight);
                double r = Math.Max(0, Theme.R10.TopLeft - 1);
                if (w > 0 && h > 0)
                {
                    var clip = new RectangleGeometry(new Rect(0, 0, w, h), r, r);
                    clip.Freeze();
                    _list.Clip = clip;
                }
            };
            // Адаптивная высота: Grid со star-строкой вместо фиксированных пикселей.
            var host = new Grid();
            host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(card, 1);
            host.Children.Add(card);
            Body.Children.Add(host);
            UpdateCount();
        }

        void BuildList()
        {
            _list = new ListBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Margin = new Thickness(1),
                Padding = new Thickness(12, 12, 16, 12),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                FocusVisualStyle = null
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
            // Виртуализация: контейнеры создаются только для видимых строк.
            VirtualizingPanel.SetIsVirtualizing(_list, true);
            VirtualizingPanel.SetCacheLengthUnit(_list, VirtualizationCacheLengthUnit.Page);
            VirtualizingPanel.SetCacheLength(_list, new VirtualizationCacheLength(1));
            _list.ItemTemplate = MakeRowTemplate();
            // Убираем стандартную подсветку выделения — журнал не «выбирается».
            _list.ItemContainerStyle = MakeContainerStyle();
            _list.PreviewMouseWheel += (s, e) =>
            {
                if (e.Delta > 0 && _autoscroll)
                {
                    _autoscroll = false;
                    PaintStreamToggles();
                }
            };
        }

        static Style MakeContainerStyle()
        {
            var st = new Style(typeof(ListBoxItem));
            st.Setters.Add(new Setter(Control.FocusVisualStyleProperty, null));
            var tmpl = new ControlTemplate(typeof(ListBoxItem));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.MarginProperty, new Thickness(0, 0, 0, 4));
            tmpl.VisualTree = presenter;
            st.Setters.Add(new Setter(TemplateProperty, tmpl));
            return st;
        }

        static DataTemplate MakeRowTemplate()
        {
            var t = new DataTemplate();

            // Оформление строк как в 9.0: скруглённая плашка с тонированным фоном
            // уровня и цветной полосой слева.
            var borderF = new FrameworkElementFactory(typeof(Border), "bd");
            borderF.SetValue(Border.CornerRadiusProperty, Theme.R6);
            borderF.SetValue(Border.PaddingProperty, new Thickness(10, 7, 10, 7));
            borderF.SetValue(Border.BorderThicknessProperty, new Thickness(2, 0, 0, 0));
            // Фон/обводка строки — из VM (замороженные снимки палитры на момент события).
            borderF.SetValue(Border.BackgroundProperty, new Binding("RowBg"));
            borderF.SetValue(Border.BorderBrushProperty, new Binding("RowBorder"));

            var g = new FrameworkElementFactory(typeof(Grid));
            g.AppendChild(Col(GridLength.Auto));
            g.AppendChild(Col(GridLength.Auto));
            g.AppendChild(Col(new GridLength(1, GridUnitType.Star)));

            var time = Col<TextBlock>(0);
            time.SetValue(TextBlock.TextProperty, new Binding("TimeText"));
            time.SetValue(TextBlock.ForegroundProperty, Theme.Frozen(Theme.TextFaint));
            time.SetValue(TextBlock.FontSizeProperty, Theme.FsSmall);
            time.SetValue(TextBlock.FontFamilyProperty, Theme.MonoFont);
            time.SetValue(FrameworkElement.WidthProperty, 68.0);
            g.AppendChild(time);

            var level = Col<TextBlock>(1);
            level.SetValue(TextBlock.TextProperty, new Binding("LevelText"));
            level.SetValue(TextBlock.ForegroundProperty, new Binding("LevelBrush"));
            level.SetValue(TextBlock.FontSizeProperty, Theme.FsTiny);
            level.SetValue(TextBlock.FontFamilyProperty, Theme.MonoFont);
            level.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            level.SetValue(FrameworkElement.WidthProperty, 48.0);
            level.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 1, 10, 0));
            g.AppendChild(level);

            var msg = Col<TextBlock>(2);
            msg.SetValue(TextBlock.TextProperty, new Binding("Text"));
            msg.SetValue(TextBlock.ForegroundProperty, Theme.Frozen(Theme.Text));
            msg.SetValue(TextBlock.FontSizeProperty, Theme.FsSmall);
            msg.SetValue(TextBlock.FontFamilyProperty, Theme.MonoFont);
            msg.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            g.AppendChild(msg);

            borderF.AppendChild(g);
            t.VisualTree = borderF;
            return t;
        }

        static FrameworkElementFactory Col(GridLength len)
        {
            return new FrameworkElementFactory(typeof(ColumnDefinition))
                .Set(ColumnDefinition.WidthProperty, len);
        }

        static FrameworkElementFactory Col<T>(int column) where T : FrameworkElement, new()
        {
            var f = new FrameworkElementFactory(typeof(T));
            f.SetValue(Grid.ColumnProperty, column);
            return f;
        }

        public override void OnShow()
        {
            Core.OnLog -= OnLog;
            Core.OnLog += OnLog;
            RebuildAll();
        }
        public override void OnHide() { Core.OnLog -= OnLog; }

        static Button MakeToolIconButton(string iconData, string tooltip, bool danger, Action onClick)
        {
            var ic = UI.Icon(iconData, 15, danger ? Theme.BrErr : Theme.BrMuted, 1.8);
            ic.VerticalAlignment = VerticalAlignment.Center;
            ic.HorizontalAlignment = HorizontalAlignment.Center;
            var bd = new Border
            {
                Width = Theme.Dense(34),
                Height = Theme.Dense(34),
                CornerRadius = Theme.R8,
                Background = Theme.BrSurface,
                BorderBrush = Theme.BrStroke,
                BorderThickness = new Thickness(1),
                Child = ic
            };
            var b = new Button
            {
                Content = bd,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = tooltip,
                Focusable = true
            };
            Ctl.StripChrome(b);
            Ctl.AutomationSetName(b, tooltip);
            b.MouseEnter += (s, e) =>
            {
                bd.Background = danger ? Theme.Alpha(Theme.Err, 30) : Theme.BrSurfaceHi;
                bd.BorderBrush = danger ? Theme.Alpha(Theme.Err, 120) : Theme.BrStrokeSoft;
                ic.Stroke = danger ? Theme.BrErr : Theme.BrText;
            };
            b.MouseLeave += (s, e) =>
            {
                bd.Background = Theme.BrSurface;
                bd.BorderBrush = b.IsKeyboardFocusWithin ? Theme.BrAccentHi : Theme.BrStroke;
                ic.Stroke = danger ? Theme.BrErr : Theme.BrMuted;
            };
            b.GotKeyboardFocus += (s, e) => { bd.BorderBrush = Theme.BrAccentHi; };
            b.LostKeyboardFocus += (s, e) => { bd.BorderBrush = Theme.BrStroke; };
            b.Click += (s, e) => onClick();
            return b;
        }

        static Button MakeSlimButton(string text, string iconData, string tooltip, Action onClick)
        {
            var b = Ctl.Button(text, iconData, 1);
            b.ToolTip = tooltip ?? text;
            var surf = Ctl.Surface(b);
            var ch = Ctl.ContentHost(b);
            if (surf != null) { surf.CornerRadius = Theme.R8; surf.Height = Theme.Dense(32); }
            if (ch != null) ch.Padding = Theme.Dense(new Thickness(10, 0, 11, 0));
            var panel = ch != null ? ch.Child as StackPanel : null;
            if (panel != null)
            {
                foreach (var child in panel.Children)
                {
                    var tb = child as TextBlock;
                    if (tb != null) tb.FontSize = Theme.FsSmall;
                }
            }
            b.Click += (s, e) => onClick();
            return b;
        }

        Button MakeStateToggle(string text, string iconData, string tooltip, Action onClick)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var ic = UI.Icon(iconData, 14, Theme.BrMuted, 1.8);
            ic.VerticalAlignment = VerticalAlignment.Center;
            ic.Margin = new Thickness(0, 0, 6, 0);
            var tb = new TextBlock
            {
                Text = text,
                FontSize = Theme.FsSmall,
                FontFamily = Theme.UiFont,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.BrMuted,
                VerticalAlignment = VerticalAlignment.Center
            };
            sp.Children.Add(ic);
            sp.Children.Add(tb);

            var bd = new Border
            {
                Height = Theme.Dense(34),
                CornerRadius = Theme.R8,
                Padding = Theme.Dense(new Thickness(11, 0, 11, 0)),
                Background = Theme.BrSurface,
                BorderBrush = Theme.BrStroke,
                BorderThickness = new Thickness(1),
                Child = sp
            };
            var b = new Button
            {
                Content = bd,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = tooltip,
                Focusable = true
            };
            Ctl.StripChrome(b);
            Ctl.AutomationSetName(b, text);
            b.Tag = new object[] { bd, ic, tb };
            b.GotKeyboardFocus += (s, e) => { bd.BorderBrush = Theme.BrAccentHi; };
            b.LostKeyboardFocus += (s, e) => { PaintStreamToggles(); };
            b.MouseEnter += (s, e) => { bd.Background = Theme.BrSurfaceHi; };
            b.MouseLeave += (s, e) => { PaintStreamToggles(); };
            b.Click += (s, e) => onClick();
            return b;
        }

        void PaintStreamToggles()
        {
            if (_pauseBtn != null)
            {
                var arr = _pauseBtn.Tag as object[];
                if (arr != null)
                {
                    var bd = (Border)arr[0];
                    var ic = (System.Windows.Shapes.Path)arr[1];
                    var tb = (TextBlock)arr[2];
                    string txt = _paused ? Loc.T("log.resume") : Loc.T("log.pause");
                    tb.Text = txt;
                    ic.Data = Geometry.Parse(_paused ? Icons.Play : Icons.Pause);
                    Ctl.AutomationSetName(_pauseBtn, txt);
                    _pauseBtn.ToolTip = txt;
                    if (_paused)
                    {
                        bd.Background = Theme.Alpha(Theme.Warn, 28);
                        bd.BorderBrush = Theme.Alpha(Theme.Warn, 115);
                        ic.Stroke = Theme.BrWarn;
                        tb.Foreground = Theme.BrWarn;
                    }
                    else
                    {
                        bd.Background = Theme.BrSurface;
                        bd.BorderBrush = _pauseBtn.IsKeyboardFocusWithin ? Theme.BrAccentHi : Theme.BrStroke;
                        ic.Stroke = Theme.BrMuted;
                        tb.Foreground = Theme.BrText;
                    }
                }
            }
            if (_scrollBtn != null)
            {
                var arr = _scrollBtn.Tag as object[];
                if (arr != null)
                {
                    var bd = (Border)arr[0];
                    var ic = (System.Windows.Shapes.Path)arr[1];
                    var tb = (TextBlock)arr[2];
                    if (_autoscroll)
                    {
                        bd.Background = Theme.BrNavPillBg;
                        bd.BorderBrush = Theme.BrNavPillBorder;
                        ic.Stroke = Theme.BrNavActiveIcon;
                        tb.Foreground = Theme.BrNavActiveFg;
                    }
                    else
                    {
                        bd.Background = Theme.BrSurface;
                        bd.BorderBrush = _scrollBtn.IsKeyboardFocusWithin ? Theme.BrAccentHi : Theme.BrStroke;
                        ic.Stroke = Theme.BrMuted;
                        tb.Foreground = Theme.BrMuted;
                    }
                }
            }
        }

        void BuildToolbar()
        {
            // Поле поиска с плейсхолдером, кнопкой сброса и подсветкой фокуса.
            var searchBorder = new Border
            {
                Background = Theme.BrSurface,
                BorderBrush = Theme.BrStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = Theme.R8,
                Height = Theme.Dense(34),
                Padding = new Thickness(10, 0, 6, 0),
                MinWidth = 180
            };
            var sg = new Grid();
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var sIcon = UI.Icon(Icons.Search, 15, Theme.BrMuted, 1.8);
            sIcon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(sIcon, 0);
            sg.Children.Add(sIcon);

            var inputLayer = new Grid { Margin = new Thickness(8, 0, 4, 0) };
            _searchPlaceholder = new TextBlock
            {
                Text = Loc.T("log.search"),
                Foreground = Theme.BrFaint,
                FontSize = Theme.FsSmall,
                FontFamily = Theme.UiFont,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            _search = new TextBox
            {
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Foreground = Theme.BrText,
                CaretBrush = Theme.BrText,
                FontSize = Theme.FsSmall,
                FontFamily = Theme.UiFont,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0)
            };
            Ctl.AutomationSetName(_search, Loc.T("log.search"));
            inputLayer.Children.Add(_searchPlaceholder);
            inputLayer.Children.Add(_search);
            Grid.SetColumn(inputLayer, 1);
            sg.Children.Add(inputLayer);

            var clearIcon = UI.Icon(Icons.Cross, 12, Theme.BrMuted, 2.0);
            var clearBd = new Border
            {
                Width = 22, Height = 22, CornerRadius = Theme.R6,
                Background = Brushes.Transparent, Child = clearIcon
            };
            _searchClearBtn = new Button
            {
                Content = clearBd,
                Cursor = System.Windows.Input.Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                ToolTip = Loc.T("log.clear")
            };
            Ctl.StripChrome(_searchClearBtn);
            _searchClearBtn.MouseEnter += (s, e) => { clearBd.Background = Theme.Alpha(Theme.Text, 18); clearIcon.Stroke = Theme.BrText; };
            _searchClearBtn.MouseLeave += (s, e) => { clearBd.Background = Brushes.Transparent; clearIcon.Stroke = Theme.BrMuted; };
            _searchClearBtn.Click += (s, e) => { _search.Text = ""; _search.Focus(); };
            Grid.SetColumn(_searchClearBtn, 2);
            sg.Children.Add(_searchClearBtn);

            searchBorder.Child = sg;
            _search.GotKeyboardFocus += (s, e) => { searchBorder.BorderBrush = Theme.BrAccent; sIcon.Stroke = Theme.BrAccent; };
            _search.LostKeyboardFocus += (s, e) => { searchBorder.BorderBrush = Theme.BrStroke; sIcon.Stroke = Theme.BrMuted; };

            var searchDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            searchDebounce.Tick += (s, e) =>
            {
                searchDebounce.Stop();
                RebuildAll();
            };
            _search.TextChanged += (s, e) =>
            {
                bool has = !string.IsNullOrEmpty(_search.Text);
                _searchPlaceholder.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
                _searchClearBtn.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
                searchDebounce.Stop();
                searchDebounce.Start();
            };
            _searchBoxEl = searchBorder;

            // Поток + быстрые действия (копировать / сохранить / очистить)
            var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _pauseBtn = MakeStateToggle(Loc.T("log.pause"), Icons.Pause, Loc.T("log.pause"), delegate
            {
                _paused = !_paused;
                PaintStreamToggles();
                UpdateCount();
            });
            _scrollBtn = MakeStateToggle(Loc.T("log.autoscroll"), Icons.Down, Loc.T("log.autoscroll"), delegate
            {
                _autoscroll = !_autoscroll;
                PaintStreamToggles();
                if (_autoscroll && _rows.Count > 0) _list.ScrollIntoView(_rows[_rows.Count - 1]);
            });
            _pauseBtn.Margin = new Thickness(0, 0, 6, 0);
            controls.Children.Add(_pauseBtn);
            controls.Children.Add(_scrollBtn);

            var sep = new Border
            {
                Width = 1, Height = 20, Background = Theme.BrStrokeSoft,
                Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center
            };
            controls.Children.Add(sep);

            var copyBtn = MakeToolIconButton(Icons.Copy, Loc.T("log.copyBtn"), false, CopyAll);
            copyBtn.Margin = new Thickness(0, 0, 6, 0);
            var saveBtn = MakeToolIconButton(Icons.Save, Loc.T("log.save"), false, SaveAll);
            saveBtn.Margin = new Thickness(0, 0, 6, 0);
            var clearBtn = MakeToolIconButton(Icons.Trash, Loc.T("log.clear"), true, delegate
            {
                lock (Core.Log) Core.Log.Clear();
                RebuildAll();
            });
            controls.Children.Add(copyBtn);
            controls.Children.Add(saveBtn);
            controls.Children.Add(clearBtn);
            _controlsEl = controls;

            _topBarHost = new Grid { Margin = new Thickness(0, 0, 0, Theme.Dense(6)) };
            _topBarHost.SizeChanged += (s, e) => ArrangeTopBar(_topBarHost.ActualWidth);
            Body.Children.Add(_topBarHost);
            ArrangeTopBar(800);
            PaintStreamToggles();
        }

        bool _topStacked;
        void ArrangeTopBar(double width)
        {
            if (_topBarHost == null || _searchBoxEl == null || _controlsEl == null) return;
            bool stack = width > 0 && width < 640;
            if (_topBarHost.Children.Count > 0 && stack == _topStacked) return;
            _topStacked = stack;
            _topBarHost.Children.Clear();
            _topBarHost.RowDefinitions.Clear();
            _topBarHost.ColumnDefinitions.Clear();
            if (!stack)
            {
                _topBarHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                _topBarHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
                _topBarHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetRow(_searchBoxEl, 0); Grid.SetColumn(_searchBoxEl, 0);
                Grid.SetRow(_controlsEl, 0); Grid.SetColumn(_controlsEl, 2);
                ((FrameworkElement)_controlsEl).HorizontalAlignment = HorizontalAlignment.Right;
                ((FrameworkElement)_controlsEl).Margin = new Thickness(0);
            }
            else
            {
                _topBarHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                _topBarHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(_searchBoxEl, 0); Grid.SetColumn(_searchBoxEl, 0);
                Grid.SetRow(_controlsEl, 1); Grid.SetColumn(_controlsEl, 0);
                ((FrameworkElement)_controlsEl).HorizontalAlignment = HorizontalAlignment.Left;
                ((FrameworkElement)_controlsEl).Margin = new Thickness(0, 8, 0, 0);
            }
            _topBarHost.Children.Add(_searchBoxEl);
            _topBarHost.Children.Add(_controlsEl);
        }

        void BuildFilterBar()
        {
            _filterCountLabels.Clear();
            _filterRepaint.Clear();
            _filterBar = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, VerticalAlignment = VerticalAlignment.Center };
            _filterBar.Children.Add(FilterChip(null, Loc.T("strat.all")));
            _filterBar.Children.Add(FilterChip(Sev.Info, "Info"));
            _filterBar.Children.Add(FilterChip(Sev.Ok, "OK"));
            _filterBar.Children.Add(FilterChip(Sev.Warn, "Warn"));
            _filterBar.Children.Add(FilterChip(Sev.Err, "Error"));

            // Сегментированный переключатель уровней (занимает весь левый блок без пустоты в ряду).
            _filterContainer = new Border
            {
                Background = Theme.BrSurfaceAlt,
                BorderBrush = Theme.BrStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = Theme.R8,
                Padding = new Thickness(3),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Center,
                Child = _filterBar
            };

            var tools = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            var diag = MakeSlimButton(Loc.T("log.diag"), Icons.Shield, Loc.T("log.diagTooltip"), CopyDiag);
            diag.Margin = new Thickness(0, 0, 8, 0);
            var winwsOut = MakeSlimButton(Loc.T("log.winwsOut"), Icons.Terminal, Loc.T("log.winwsOut"), CopyWinwsOutput);
            tools.Children.Add(diag);
            tools.Children.Add(winwsOut);
            _toolsEl = tools;

            _subBarHost = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            _subBarHost.SizeChanged += (s, e) => ArrangeSubBar(_subBarHost.ActualWidth);
            Body.Children.Add(_subBarHost);
            ArrangeSubBar(800);
        }

        bool _subStacked;
        void ArrangeSubBar(double width)
        {
            if (_subBarHost == null || _filterContainer == null || _toolsEl == null) return;
            bool stack = width > 0 && width < 720;
            if (_subBarHost.Children.Count > 0 && stack == _subStacked) return;
            _subStacked = stack;
            _subBarHost.Children.Clear();
            _subBarHost.RowDefinitions.Clear();
            _subBarHost.ColumnDefinitions.Clear();
            if (!stack)
            {
                _subBarHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                _subBarHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
                _subBarHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetRow(_filterContainer, 0); Grid.SetColumn(_filterContainer, 0);
                Grid.SetRow(_toolsEl, 0); Grid.SetColumn(_toolsEl, 2);
                ((FrameworkElement)_toolsEl).HorizontalAlignment = HorizontalAlignment.Right;
                ((FrameworkElement)_toolsEl).Margin = new Thickness(0);
            }
            else
            {
                _subBarHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                _subBarHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(_filterContainer, 0); Grid.SetColumn(_filterContainer, 0);
                Grid.SetRow(_toolsEl, 1); Grid.SetColumn(_toolsEl, 0);
                ((FrameworkElement)_toolsEl).HorizontalAlignment = HorizontalAlignment.Left;
                ((FrameworkElement)_toolsEl).Margin = new Thickness(0, 8, 0, 0);
            }
            _subBarHost.Children.Add(_filterContainer);
            _subBarHost.Children.Add(_toolsEl);
        }

        Button FilterChip(Sev? level, string label)
        {
            var b = new Button
            {
                Cursor = System.Windows.Input.Cursors.Hand,
                Margin = new Thickness(1, 0, 1, 0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Focusable = true
            };
            Ctl.StripChrome(b);

            var sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            if (level.HasValue)
            {
                var dot = new System.Windows.Shapes.Ellipse
                {
                    Width = 6, Height = 6,
                    Fill = Theme.Frozen(UI2.SevColor(level.Value)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                sp.Children.Add(dot);
            }
            var tb = new TextBlock
            {
                Text = label, FontSize = Theme.FsSmall, FontFamily = Theme.UiFont,
                FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center
            };
            sp.Children.Add(tb);

            var cnt = new TextBlock
            {
                Text = "0", FontSize = Theme.FsTiny, FontFamily = Theme.MonoFont,
                Foreground = Theme.BrFaint, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 1, 0, 0)
            };
            sp.Children.Add(cnt);
            _filterCountLabels[FilterKey(level)] = cnt;

            var bd = new Border
            {
                CornerRadius = Theme.R6,
                Padding = Theme.Dense(new Thickness(9, 4, 9, 4)),
                BorderThickness = new Thickness(1),
                Child = sp
            };
            b.Content = bd;
            Action paint = delegate
            {
                bool on = _levelFilter == level;
                if (on)
                {
                    bd.Background = level.HasValue ? Theme.Alpha(UI2.SevColor(level.Value), 30) : Theme.BrNavPillBg;
                    bd.BorderBrush = level.HasValue ? Theme.Alpha(UI2.SevColor(level.Value), 110) : Theme.BrNavPillBorder;
                    tb.Foreground = level.HasValue ? Theme.Frozen(UI2.SevColor(level.Value)) : Theme.BrNavActiveFg;
                    cnt.Foreground = tb.Foreground;
                }
                else
                {
                    bd.Background = Brushes.Transparent;
                    bd.BorderBrush = b.IsKeyboardFocusWithin ? Theme.BrAccentHi : Brushes.Transparent;
                    tb.Foreground = Theme.BrMuted;
                    cnt.Foreground = Theme.BrFaint;
                }
            };
            paint();
            _filterRepaint[FilterKey(level)] = paint;
            b.MouseEnter += (s, e) => { if (_levelFilter != level) { bd.Background = Theme.Alpha(Theme.Text, 12); tb.Foreground = Theme.BrText; } };
            b.MouseLeave += (s, e) => paint();
            b.GotKeyboardFocus += (s, e) => paint();
            b.LostKeyboardFocus += (s, e) => paint();
            b.Click += (s, e) => { _levelFilter = level; RepaintFilters(); RebuildAll(); };
            Ctl.AutomationSetName(b, label);
            return b;
        }

        void RepaintFilters()
        {
            foreach (var paint in _filterRepaint.Values) paint();
        }

        void UpdateFilterCounts()
        {
            int all = 0, info = 0, ok = 0, warn = 0, err = 0;
            lock (Core.Log)
            {
                all = Core.Log.Count;
                foreach (var e in Core.Log)
                {
                    if (e.Level == Sev.Info) info++;
                    else if (e.Level == Sev.Ok) ok++;
                    else if (e.Level == Sev.Warn) warn++;
                    else if (e.Level == Sev.Err) err++;
                }
            }
            SetFilterCount(null, all);
            SetFilterCount(Sev.Info, info);
            SetFilterCount(Sev.Ok, ok);
            SetFilterCount(Sev.Warn, warn);
            SetFilterCount(Sev.Err, err);
        }

        void SetFilterCount(Sev? level, int n)
        {
            TextBlock tb;
            if (_filterCountLabels.TryGetValue(FilterKey(level), out tb) && tb != null)
            {
                tb.Text = n.ToString();
                tb.Opacity = n > 0 || _levelFilter == level ? 1.0 : 0.45;
            }
        }

        void OnLog(LogEvent e)
        {
            if (_paused) return;
            try
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)delegate
                {
                    if (_paused) return;
                    if (!Match(e)) { UpdateFilterCounts(); return; }
                    AddLine(MakeRow(e));
                    UpdateCount();
                    if (_autoscroll && _rows.Count > 0) _list.ScrollIntoView(_rows[_rows.Count - 1]);
                });
            }
            catch { }
        }

        LogRow MakeRow(LogEvent e)
        {
            var accent = UI2.SevColor(e.Level);
            return new LogRow
            {
                Time = e.Time,
                Level = e.Level,
                Text = e.Text,
                TimeText = e.Time.ToString("HH:mm:ss"),
                LevelText = LevelName(e.Level),
                LevelBrush = Theme.Frozen(accent),
                RowBg = Theme.Alpha(accent, 10),
                RowBorder = Theme.Alpha(accent, 54)
            };
        }

        void AddLine(LogRow row)
        {
            _rows.Add(row);
            // Виртуализация рисует только видимое; ограничиваем лишь саму коллекцию.
            if (_rows.Count > MaxRows) _rows.RemoveAt(0);
            _list.Items.Add(row);
            while (_list.Items.Count > MaxRows) _list.Items.RemoveAt(0);
        }

        bool Match(LogEvent e)
        {
            if (_levelFilter.HasValue && e.Level != _levelFilter.Value) return false;
            string q = (_search.Text ?? "").Trim().ToLowerInvariant();
            if (q.Length > 0 && e.Text.ToLowerInvariant().IndexOf(q) < 0) return false;
            return true;
        }

        static string LevelName(Sev level)
        {
            if (level == Sev.Ok) return "OK";
            if (level == Sev.Warn) return "WARN";
            if (level == Sev.Err) return "ERROR";
            if (level == Sev.Progress) return "WORK";
            return "INFO";
        }

        void UpdateCount()
        {
            if (_statusPillHost != null)
            {
                string txt = string.Format(Loc.T("log.events"), _rows.Count)
                    + " · " + (_paused ? Loc.T("log.paused") : Loc.T("log.live"));
                var pill = Pill.Make(_paused ? Sev.Warn : Sev.Ok, txt);
                pill.HorizontalAlignment = HorizontalAlignment.Right;
                _statusPillHost.Child = pill;
            }
            UpdateFilterCounts();
        }

        // Коллекция строк UI: виртуализация делает рендер дешёвым, лимит держим
        // только ради памяти самих объектов.
        const int MaxRows = 1500;

        void RebuildAll()
        {
            _rows.Clear();
            _list.Items.Clear();
            lock (Core.Log)
                foreach (var e in Core.Log)
                    if (Match(e)) AddLine(MakeRow(e));
            UpdateCount();
            if (_autoscroll && _rows.Count > 0) _list.ScrollIntoView(_rows[_rows.Count - 1]);
        }

        string AllText()
        {
            var sb = new System.Text.StringBuilder();
            lock (Core.Log)
                foreach (var e in Core.Log)
                    sb.AppendLine(e.Time.ToString("HH:mm:ss") + " [" + e.Level + "] " + e.Text);
            return sb.ToString();
        }

        void CopyAll()
        {
            try { Clipboard.SetText(AllText()); Core.Good(Loc.T("log.copied")); }
            catch (Exception ex) { Core.Fail(string.Format(Loc.T("log.copyErr"), ex.Message)); }
        }

        void SaveAll()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lantern", "logs");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "lantern-log-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                using (var sw = new StreamWriter(fs, Encoding.UTF8))
                {
                    sw.Write(AllText());
                }
                Core.Good(string.Format(Loc.T("log.saved"), path));
                Core.OpenFile(path);
            }
            catch (Exception ex) { Core.Fail(string.Format(Loc.T("log.saveErr"), ex.Message)); }
        }

        void CopyDiag()
        {
            Core.Info(Loc.T("check.diagRunning"));
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string d = Core.Diagnostics();
                    Dispatcher.Invoke((Action)delegate
                    {
                        try
                        {
                            Clipboard.SetText(d);
                            Core.Good(Loc.T("log.diagCopied"));
                        }
                        catch (Exception ex) { Core.Fail(string.Format(Loc.T("log.diagErr"), ex.Message)); }
                    });
                }
                catch (Exception ex)
                {
                    try { Dispatcher.Invoke((Action)delegate { Core.Fail(string.Format(Loc.T("log.diagErr"), ex.Message)); }); } catch { }
                }
            });
        }

        void CopyWinwsOutput()
        {
            try
            {
                string d = Core.WinwsLogAll();
                if (string.IsNullOrWhiteSpace(d))
                {
                    Core.Warn(Loc.T("log.winwsEmpty"));
                    return;
                }
                Clipboard.SetText(d);
                Core.Good(Loc.T("log.winwsCopied"));
            }
            catch (Exception ex) { Core.Fail(string.Format(Loc.T("log.diagErr"), ex.Message)); }
        }
    }

    // Мини-хелперы для компактной сборки шаблона из кода.
    internal static class TemplateEx
    {
        public static FrameworkElementFactory Set(this FrameworkElementFactory f, DependencyProperty p, object v)
        { f.SetValue(p, v); return f; }
    }
}
