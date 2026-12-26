using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace YouTubeFixer
{
    public class MainWindow : Window
    {
        private TextBlock _networkInfoText;
        private Border _heroCard;
        private Border _heroIconCircle;
        private TextBlock _heroIconText;
        private TextBlock _heroTitle;
        private TextBlock _heroSubtitle;
        private Border _methodBadge;
        private TextBlock _methodBadgeText;
        private Border _bgInfoBanner;
        private TextBlock _bgInfoTitle;
        private TextBlock _bgInfoSub;

        private Button _btnFix;
        private Button _btnOpenYouTube;
        private Button _btnRecheck;
        private Button _btnCloseApp;
        private Button _btnFriendlyReset;
        private bool _closeBtnIsDisconnectVpn;
        private NetworkIdentity _currentNetwork;

        private Border _progressCard;
        private Canvas _spinnerCanvas;
        private Border _progressDoneBadge;
        private TextBlock _progressDoneIcon;
        private TextBlock _progressHeadline;
        private TextBlock _progressSubtext;
        private TextBlock _progressTimerText;
        private ProgressBar _progressBar;
        private Button _btnCancel;
        private Button _btnHideProgress;
        private StackPanel _stepsPanel;
        private Ellipse _spinnerArc;
        private RotateTransform _spinnerRotate;

        private Expander _vpnExpander;
        private TextBox _vpnKeyBox;
        private RadioButton _vpnModeOnlyYouTube;
        private RadioButton _vpnModeForeignOnly;
        private RadioButton _vpnModeAllTraffic;
        private Button _btnVpnConnect;
        private Button _btnVpnDisconnect;
        private TextBlock _vpnStatusText;

        private Expander _techExpander;
        private TextBox _logBox;
        private TextBlock _zapretInfoText;

        private List<RepairStep> _steps;
        private List<TextBlock> _stepIcons;
        private List<TextBlock> _stepTitles;
        private List<TextBlock> _stepDetails;

        private CancellationTokenSource _activeCts;
        private DispatcherTimer _elapsedTimer;
        private Stopwatch _elapsedWatch;
        private bool _isBusy;

        public MainWindow()
        {
            Title = "Помощник YouTube";
            Width = 630;
            MinWidth = 540;
            SizeToContent = SizeToContent.Height;
            MaxHeight = SystemParameters.WorkArea.Height - 36;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.CanMinimize;
            Background = BrushFromHex("#F3F5F9");
            FontFamily = new FontFamily("Segoe UI");

            BuildUi();
            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;
        }

        private void BuildUi()
        {
            ScrollViewer scroller = new ScrollViewer();
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;

            StackPanel root = new StackPanel();
            root.Margin = new Thickness(24, 22, 24, 22);

            // Header row
            Grid headerGrid = new Grid();
            headerGrid.Margin = new Thickness(0, 0, 0, 14);
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleStack = new StackPanel();
            TextBlock appTitle = new TextBlock();
            appTitle.Text = "Помощник YouTube";
            appTitle.FontSize = 20;
            appTitle.FontWeight = FontWeights.SemiBold;
            appTitle.Foreground = BrushFromHex("#111827");
            titleStack.Children.Add(appTitle);

            TextBlock appSub = new TextBlock();
            appSub.Text = "Автоматическая проверка и настройка доступа";
            appSub.FontSize = 12.5;
            appSub.Foreground = BrushFromHex("#6B7280");
            appSub.Margin = new Thickness(0, 2, 0, 0);
            titleStack.Children.Add(appSub);

            _networkInfoText = new TextBlock();
            _networkInfoText.Text = "Определяю текущую сеть...";
            _networkInfoText.FontSize = 11.5;
            _networkInfoText.Foreground = BrushFromHex("#9CA3AF");
            _networkInfoText.Margin = new Thickness(0, 2, 0, 0);
            titleStack.Children.Add(_networkInfoText);
            headerGrid.Children.Add(titleStack);

            Border verBadge = new Border();
            verBadge.Background = BrushFromHex("#E5E7EB");
            verBadge.CornerRadius = new CornerRadius(10);
            verBadge.Padding = new Thickness(10, 4, 10, 4);
            verBadge.VerticalAlignment = VerticalAlignment.Center;
            TextBlock verText = new TextBlock();
            verText.Text = "v1.2";
            verText.FontSize = 11.5;
            verText.Foreground = BrushFromHex("#4B5563");
            verBadge.Child = verText;
            Grid.SetColumn(verBadge, 1);
            headerGrid.Children.Add(verBadge);

            root.Children.Add(headerGrid);

            // Hero Status Card
            _heroCard = CreateCard(new Thickness(22, 20, 22, 20));
            _heroCard.Margin = new Thickness(0, 0, 0, 14);

            Grid heroGrid = new Grid();
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _heroIconCircle = new Border();
            _heroIconCircle.Width = 58;
            _heroIconCircle.Height = 58;
            _heroIconCircle.CornerRadius = new CornerRadius(29);
            _heroIconCircle.Background = BrushFromHex("#DBEAFE");
            _heroIconCircle.VerticalAlignment = VerticalAlignment.Center;
            _heroIconCircle.Margin = new Thickness(0, 0, 18, 0);

            _heroIconText = new TextBlock();
            _heroIconText.Text = "●";
            _heroIconText.FontSize = 26;
            _heroIconText.FontWeight = FontWeights.Bold;
            _heroIconText.Foreground = BrushFromHex("#2563EB");
            _heroIconText.HorizontalAlignment = HorizontalAlignment.Center;
            _heroIconText.VerticalAlignment = VerticalAlignment.Center;
            _heroIconCircle.Child = _heroIconText;
            heroGrid.Children.Add(_heroIconCircle);

            StackPanel heroTextStack = new StackPanel();
            heroTextStack.VerticalAlignment = VerticalAlignment.Center;

            _heroTitle = new TextBlock();
            _heroTitle.Text = "Проверяю YouTube...";
            _heroTitle.FontSize = 21;
            _heroTitle.FontWeight = FontWeights.SemiBold;
            _heroTitle.Foreground = BrushFromHex("#111827");
            _heroTitle.TextWrapping = TextWrapping.Wrap;
            heroTextStack.Children.Add(_heroTitle);

            _heroSubtitle = new TextBlock();
            _heroSubtitle.Text = "Подождите несколько секунд, проверяю сайт и загрузку видео.";
            _heroSubtitle.FontSize = 13.5;
            _heroSubtitle.Foreground = BrushFromHex("#4B5563");
            _heroSubtitle.TextWrapping = TextWrapping.Wrap;
            _heroSubtitle.Margin = new Thickness(0, 4, 0, 0);
            heroTextStack.Children.Add(_heroSubtitle);

            _methodBadge = new Border();
            _methodBadge.Background = BrushFromHex("#F3F4F6");
            _methodBadge.CornerRadius = new CornerRadius(8);
            _methodBadge.Padding = new Thickness(9, 3, 9, 3);
            _methodBadge.Margin = new Thickness(0, 8, 0, 0);
            _methodBadge.HorizontalAlignment = HorizontalAlignment.Left;
            _methodBadge.Visibility = Visibility.Collapsed;
            _methodBadgeText = new TextBlock();
            _methodBadgeText.FontSize = 11.5;
            _methodBadgeText.Foreground = BrushFromHex("#374151");
            _methodBadge.Child = _methodBadgeText;
            heroTextStack.Children.Add(_methodBadge);

            Grid.SetColumn(heroTextStack, 1);
            heroGrid.Children.Add(heroTextStack);

            StackPanel heroOuter = new StackPanel();
            heroOuter.Children.Add(heroGrid);

            // Crystal-clear background/autostart reassurance banner
            _bgInfoBanner = new Border();
            _bgInfoBanner.Background = BrushFromHex("#F0FDF4");
            _bgInfoBanner.BorderBrush = BrushFromHex("#BBF7D0");
            _bgInfoBanner.BorderThickness = new Thickness(1);
            _bgInfoBanner.CornerRadius = new CornerRadius(10);
            _bgInfoBanner.Padding = new Thickness(12, 9, 12, 9);
            _bgInfoBanner.Margin = new Thickness(0, 14, 0, 0);
            _bgInfoBanner.Visibility = Visibility.Collapsed;

            StackPanel bgStack = new StackPanel();
            _bgInfoTitle = new TextBlock();
            _bgInfoTitle.Text = "Окно можно закрыть — всё работает в фоне само.";
            _bgInfoTitle.FontSize = 12.5;
            _bgInfoTitle.FontWeight = FontWeights.SemiBold;
            _bgInfoTitle.Foreground = BrushFromHex("#166534");
            _bgInfoTitle.TextWrapping = TextWrapping.Wrap;
            bgStack.Children.Add(_bgInfoTitle);

            _bgInfoSub = new TextBlock();
            _bgInfoSub.Text = "После перезагрузки компьютера обход включится автоматически. Запускайте эту программу снова, только если YouTube опять перестанет открываться.";
            _bgInfoSub.FontSize = 11.8;
            _bgInfoSub.Foreground = BrushFromHex("#15803D");
            _bgInfoSub.TextWrapping = TextWrapping.Wrap;
            _bgInfoSub.Margin = new Thickness(0, 2, 0, 0);
            bgStack.Children.Add(_bgInfoSub);

            _bgInfoBanner.Child = bgStack;
            heroOuter.Children.Add(_bgInfoBanner);

            _heroCard.Child = heroOuter;
            root.Children.Add(_heroCard);

            // Primary Action Buttons
            StackPanel actionPanel = new StackPanel();
            actionPanel.Margin = new Thickness(0, 0, 0, 14);

            _btnFix = CreateRoundedButton("Починить YouTube", "#2563EB", "#1D4ED8", "#FFFFFF", 50, 16, FontWeights.SemiBold);
            _btnFix.Click += OnFixClicked;
            actionPanel.Children.Add(_btnFix);

            Grid subBtnGrid = new Grid();
            subBtnGrid.Margin = new Thickness(0, 10, 0, 0);
            subBtnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            subBtnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            subBtnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            subBtnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            subBtnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _btnOpenYouTube = CreateRoundedButton("Открыть YouTube", "#16A34A", "#15803D", "#FFFFFF", 40, 13.5, FontWeights.Medium);
            _btnOpenYouTube.Visibility = Visibility.Collapsed;
            _btnOpenYouTube.Click += OnOpenYouTubeClicked;
            subBtnGrid.Children.Add(_btnOpenYouTube);

            _btnRecheck = CreateRoundedButton("Перепроверить", "#FFFFFF", "#F3F4F6", "#1F2937", 40, 13.5, FontWeights.Medium);
            _btnRecheck.BorderBrush = BrushFromHex("#D1D5DB");
            _btnRecheck.BorderThickness = new Thickness(1);
            _btnRecheck.Click += OnRecheckClicked;
            Grid.SetColumn(_btnRecheck, 2);
            subBtnGrid.Children.Add(_btnRecheck);

            _btnCloseApp = CreateRoundedButton("Закрыть окно", "#EFF6FF", "#DBEAFE", "#1D4ED8", 40, 13, FontWeights.Medium);
            _btnCloseApp.BorderBrush = BrushFromHex("#BFDBFE");
            _btnCloseApp.BorderThickness = new Thickness(1);
            _btnCloseApp.Padding = new Thickness(14, 0, 14, 0);
            _btnCloseApp.Visibility = Visibility.Collapsed;
            _btnCloseApp.Click += delegate(object s, RoutedEventArgs ev)
            {
                if (_closeBtnIsDisconnectVpn)
                {
                    OnVpnDisconnectClicked(s, ev);
                }
                else
                {
                    Close();
                }
            };
            Grid.SetColumn(_btnCloseApp, 4);
            subBtnGrid.Children.Add(_btnCloseApp);

            actionPanel.Children.Add(subBtnGrid);

            // Prominent, calm, user-friendly reset button for regular users
            _btnFriendlyReset = CreateRoundedButton(
                "Отключить обход и вернуть всё как было",
                "#FFFFFF",
                "#FEF2F2",
                "#4B5563",
                36,
                12.5,
                FontWeights.Normal);
            _btnFriendlyReset.Margin = new Thickness(0, 10, 0, 0);
            _btnFriendlyReset.BorderBrush = BrushFromHex("#E5E7EB");
            _btnFriendlyReset.BorderThickness = new Thickness(1);
            _btnFriendlyReset.ToolTip = "Остановит все запущенные программой процессы и вернёт обычные настройки интернета";
            _btnFriendlyReset.Click += OnFriendlyResetClicked;
            actionPanel.Children.Add(_btnFriendlyReset);

            root.Children.Add(actionPanel);

            // Progress Card (shown during and after repair)
            _progressCard = CreateCard(new Thickness(20, 18, 20, 18));
            _progressCard.Margin = new Thickness(0, 0, 0, 14);
            _progressCard.Visibility = Visibility.Collapsed;

            StackPanel progStack = new StackPanel();

            Grid progHeader = new Grid();
            progHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            progHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            progHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Status indicator container: spinning ring while running, static badge when finished
            Grid indicatorHost = new Grid();
            indicatorHost.Width = 26;
            indicatorHost.Height = 26;
            indicatorHost.Margin = new Thickness(0, 0, 12, 0);
            indicatorHost.VerticalAlignment = VerticalAlignment.Center;

            _spinnerCanvas = new Canvas();
            _spinnerCanvas.Width = 24;
            _spinnerCanvas.Height = 24;
            _spinnerCanvas.HorizontalAlignment = HorizontalAlignment.Center;
            _spinnerCanvas.VerticalAlignment = VerticalAlignment.Center;

            Ellipse bgRing = new Ellipse();
            bgRing.Width = 22;
            bgRing.Height = 22;
            bgRing.Stroke = BrushFromHex("#E5E7EB");
            bgRing.StrokeThickness = 3;
            Canvas.SetLeft(bgRing, 1);
            Canvas.SetTop(bgRing, 1);
            _spinnerCanvas.Children.Add(bgRing);

            _spinnerArc = new Ellipse();
            _spinnerArc.Width = 22;
            _spinnerArc.Height = 22;
            _spinnerArc.Stroke = BrushFromHex("#2563EB");
            _spinnerArc.StrokeThickness = 3;
            _spinnerArc.StrokeDashArray = new DoubleCollection(new double[] { 2.5, 10 });
            _spinnerArc.StrokeDashCap = PenLineCap.Round;
            _spinnerRotate = new RotateTransform(0, 11, 11);
            _spinnerArc.RenderTransform = _spinnerRotate;
            Canvas.SetLeft(_spinnerArc, 1);
            Canvas.SetTop(_spinnerArc, 1);
            _spinnerCanvas.Children.Add(_spinnerArc);
            indicatorHost.Children.Add(_spinnerCanvas);

            _progressDoneBadge = new Border();
            _progressDoneBadge.Width = 24;
            _progressDoneBadge.Height = 24;
            _progressDoneBadge.CornerRadius = new CornerRadius(12);
            _progressDoneBadge.Background = BrushFromHex("#DCFCE7");
            _progressDoneBadge.Visibility = Visibility.Collapsed;
            _progressDoneBadge.HorizontalAlignment = HorizontalAlignment.Center;
            _progressDoneBadge.VerticalAlignment = VerticalAlignment.Center;

            _progressDoneIcon = new TextBlock();
            _progressDoneIcon.Text = "✓";
            _progressDoneIcon.FontSize = 13.5;
            _progressDoneIcon.FontWeight = FontWeights.Bold;
            _progressDoneIcon.Foreground = BrushFromHex("#16A34A");
            _progressDoneIcon.HorizontalAlignment = HorizontalAlignment.Center;
            _progressDoneIcon.VerticalAlignment = VerticalAlignment.Center;
            _progressDoneBadge.Child = _progressDoneIcon;
            indicatorHost.Children.Add(_progressDoneBadge);

            progHeader.Children.Add(indicatorHost);

            StackPanel progTitleStack = new StackPanel();
            _progressHeadline = new TextBlock();
            _progressHeadline.Text = "Выполняю настройку...";
            _progressHeadline.FontSize = 15;
            _progressHeadline.FontWeight = FontWeights.SemiBold;
            _progressHeadline.Foreground = BrushFromHex("#111827");
            _progressHeadline.TextWrapping = TextWrapping.Wrap;
            progTitleStack.Children.Add(_progressHeadline);

            _progressSubtext = new TextBlock();
            _progressSubtext.Text = "Не закрывайте окно, программа работает.";
            _progressSubtext.FontSize = 12.5;
            _progressSubtext.Foreground = BrushFromHex("#4B5563");
            _progressSubtext.TextWrapping = TextWrapping.Wrap;
            _progressSubtext.Margin = new Thickness(0, 2, 0, 0);
            progTitleStack.Children.Add(_progressSubtext);

            Grid.SetColumn(progTitleStack, 1);
            progHeader.Children.Add(progTitleStack);

            _progressTimerText = new TextBlock();
            _progressTimerText.Text = "00:00";
            _progressTimerText.FontSize = 12.5;
            _progressTimerText.FontWeight = FontWeights.Medium;
            _progressTimerText.Foreground = BrushFromHex("#6B7280");
            _progressTimerText.VerticalAlignment = VerticalAlignment.Top;
            _progressTimerText.Margin = new Thickness(10, 2, 0, 0);
            Grid.SetColumn(_progressTimerText, 2);
            progHeader.Children.Add(_progressTimerText);

            progStack.Children.Add(progHeader);

            _progressBar = new ProgressBar();
            _progressBar.Height = 8;
            _progressBar.Minimum = 0;
            _progressBar.Maximum = 100;
            _progressBar.Value = 5;
            _progressBar.Margin = new Thickness(0, 14, 0, 12);
            _progressBar.Foreground = BrushFromHex("#2563EB");
            _progressBar.Background = BrushFromHex("#E5E7EB");
            _progressBar.BorderThickness = new Thickness(0);
            progStack.Children.Add(_progressBar);

            _stepsPanel = new StackPanel();
            InitStepViews();
            progStack.Children.Add(_stepsPanel);

            StackPanel progFooter = new StackPanel();
            progFooter.Orientation = Orientation.Horizontal;
            progFooter.HorizontalAlignment = HorizontalAlignment.Right;
            progFooter.Margin = new Thickness(0, 12, 0, 0);

            _btnCancel = CreateRoundedButton("Остановить", "#F3F4F6", "#E5E7EB", "#374151", 34, 12.5, FontWeights.Medium);
            _btnCancel.Width = 120;
            _btnCancel.Click += OnCancelClicked;
            progFooter.Children.Add(_btnCancel);

            _btnHideProgress = CreateRoundedButton("Скрыть детали", "#F3F4F6", "#E5E7EB", "#374151", 34, 12.5, FontWeights.Medium);
            _btnHideProgress.Padding = new Thickness(14, 0, 14, 0);
            _btnHideProgress.Visibility = Visibility.Collapsed;
            _btnHideProgress.Click += delegate { _progressCard.Visibility = Visibility.Collapsed; };
            progFooter.Children.Add(_btnHideProgress);

            progStack.Children.Add(progFooter);

            _progressCard.Child = progStack;
            root.Children.Add(_progressCard);

            // VPN Key / Subscription Expander Card
            Border vpnCard = CreateCard(new Thickness(16, 12, 16, 12));
            vpnCard.Margin = new Thickness(0, 0, 0, 12);

            _vpnExpander = new Expander();
            _vpnExpander.IsExpanded = false;
            _vpnExpander.Header = CreateExpanderHeader("Другой способ: VPN-ключ или подписка", "На случай, если провайдер полностью блокирует zapret");

            StackPanel vpnBody = new StackPanel();
            vpnBody.Margin = new Thickness(0, 12, 0, 2);

            TextBlock vpnHint = new TextBlock();
            vpnHint.Text = "Вставьте VPN-ключ (vless://, trojan://, ss://, vmess://, hy2://) или ссылку на подписку (https://...):";
            vpnHint.FontSize = 12;
            vpnHint.Foreground = BrushFromHex("#4B5563");
            vpnHint.TextWrapping = TextWrapping.Wrap;
            vpnBody.Children.Add(vpnHint);

            Grid keyRow = new Grid();
            keyRow.Margin = new Thickness(0, 8, 0, 10);
            keyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            keyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            keyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _vpnKeyBox = new TextBox();
            _vpnKeyBox.Height = 36;
            _vpnKeyBox.VerticalContentAlignment = VerticalAlignment.Center;
            _vpnKeyBox.Padding = new Thickness(10, 0, 10, 0);
            _vpnKeyBox.FontSize = 12.5;
            _vpnKeyBox.BorderBrush = BrushFromHex("#D1D5DB");
            _vpnKeyBox.BorderThickness = new Thickness(1);
            keyRow.Children.Add(_vpnKeyBox);

            Button btnPaste = CreateRoundedButton("Вставить", "#F3F4F6", "#E5E7EB", "#1F2937", 36, 12.5, FontWeights.Medium);
            btnPaste.Padding = new Thickness(14, 0, 14, 0);
            btnPaste.Click += delegate
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        _vpnKeyBox.Text = Clipboard.GetText().Trim();
                    }
                }
                catch { }
            };
            Grid.SetColumn(btnPaste, 2);
            keyRow.Children.Add(btnPaste);
            vpnBody.Children.Add(keyRow);

            // 3 Clear Routing Modes
            StackPanel modePanel = new StackPanel();
            modePanel.Margin = new Thickness(2, 0, 0, 10);

            _vpnModeOnlyYouTube = new RadioButton();
            _vpnModeOnlyYouTube.GroupName = "VpnRoutingMode";
            _vpnModeOnlyYouTube.Content = "Только YouTube (остальные сайты напрямую)";
            _vpnModeOnlyYouTube.FontSize = 12.5;
            _vpnModeOnlyYouTube.Foreground = BrushFromHex("#1F2937");
            _vpnModeOnlyYouTube.Margin = new Thickness(0, 2, 0, 4);
            modePanel.Children.Add(_vpnModeOnlyYouTube);

            _vpnModeForeignOnly = new RadioButton();
            _vpnModeForeignOnly.GroupName = "VpnRoutingMode";
            _vpnModeForeignOnly.Content = "Все зарубежные через VPN, российские напрямую (рекомендуется)";
            _vpnModeForeignOnly.FontSize = 12.5;
            _vpnModeForeignOnly.FontWeight = FontWeights.Medium;
            _vpnModeForeignOnly.Foreground = BrushFromHex("#111827");
            _vpnModeForeignOnly.IsChecked = true;
            _vpnModeForeignOnly.Margin = new Thickness(0, 2, 0, 4);
            modePanel.Children.Add(_vpnModeForeignOnly);

            _vpnModeAllTraffic = new RadioButton();
            _vpnModeAllTraffic.GroupName = "VpnRoutingMode";
            _vpnModeAllTraffic.Content = "Весь интернет через VPN";
            _vpnModeAllTraffic.FontSize = 12.5;
            _vpnModeAllTraffic.Foreground = BrushFromHex("#1F2937");
            _vpnModeAllTraffic.Margin = new Thickness(0, 2, 0, 2);
            modePanel.Children.Add(_vpnModeAllTraffic);

            vpnBody.Children.Add(modePanel);

            Grid vpnBtnGrid = new Grid();
            vpnBtnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            vpnBtnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            vpnBtnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _btnVpnConnect = CreateRoundedButton("Подключить", "#0F766E", "#115E59", "#FFFFFF", 38, 13, FontWeights.SemiBold);
            _btnVpnConnect.Click += OnVpnConnectClicked;
            vpnBtnGrid.Children.Add(_btnVpnConnect);

            _btnVpnDisconnect = CreateRoundedButton("Отключить VPN", "#FEE2E2", "#FECACA", "#991B1B", 38, 12.5, FontWeights.Medium);
            _btnVpnDisconnect.Padding = new Thickness(14, 0, 14, 0);
            _btnVpnDisconnect.Click += OnVpnDisconnectClicked;
            Grid.SetColumn(_btnVpnDisconnect, 2);
            vpnBtnGrid.Children.Add(_btnVpnDisconnect);
            vpnBody.Children.Add(vpnBtnGrid);

            _vpnStatusText = new TextBlock();
            _vpnStatusText.FontSize = 12;
            _vpnStatusText.Foreground = BrushFromHex("#4B5563");
            _vpnStatusText.TextWrapping = TextWrapping.Wrap;
            _vpnStatusText.Margin = new Thickness(0, 8, 0, 0);
            _vpnStatusText.Visibility = Visibility.Collapsed;
            vpnBody.Children.Add(_vpnStatusText);

            _vpnExpander.Content = vpnBody;
            vpnCard.Child = _vpnExpander;
            root.Children.Add(vpnCard);

            // Tech / Master Expander Card (collapsed by default)
            Border techCard = CreateCard(new Thickness(16, 12, 16, 12));
            _techExpander = new Expander();
            _techExpander.IsExpanded = false;
            _techExpander.Header = CreateExpanderHeader("Для мастера / Настройки", "Журнал работы, отчёт и ярлык на Рабочий стол");

            StackPanel techBody = new StackPanel();
            techBody.Margin = new Thickness(0, 10, 0, 2);

            _zapretInfoText = new TextBlock();
            _zapretInfoText.FontSize = 12;
            _zapretInfoText.Foreground = BrushFromHex("#4B5563");
            _zapretInfoText.TextWrapping = TextWrapping.Wrap;
            _zapretInfoText.Margin = new Thickness(0, 0, 0, 8);
            techBody.Children.Add(_zapretInfoText);

            _logBox = new TextBox();
            _logBox.Height = 145;
            _logBox.IsReadOnly = true;
            _logBox.TextWrapping = TextWrapping.Wrap;
            _logBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _logBox.FontFamily = new FontFamily("Consolas");
            _logBox.FontSize = 11.2;
            _logBox.Background = BrushFromHex("#F9FAFB");
            _logBox.BorderBrush = BrushFromHex("#D1D5DB");
            _logBox.BorderThickness = new Thickness(1);
            _logBox.Padding = new Thickness(8);
            techBody.Children.Add(_logBox);

            WrapPanel techBtns = new WrapPanel();
            techBtns.Margin = new Thickness(0, 10, 0, 0);

            Button btnReport = CreateRoundedButton("Сохранить отчёт", "#FFFFFF", "#F3F4F6", "#1F2937", 34, 12, FontWeights.Medium);
            btnReport.BorderBrush = BrushFromHex("#D1D5DB");
            btnReport.BorderThickness = new Thickness(1);
            btnReport.Padding = new Thickness(12, 0, 12, 0);
            btnReport.Margin = new Thickness(0, 0, 8, 6);
            btnReport.Click += OnSaveReportClicked;
            techBtns.Children.Add(btnReport);

            Button btnShortcut = CreateRoundedButton("Ярлык на Рабочий стол", "#FFFFFF", "#F3F4F6", "#1F2937", 34, 12, FontWeights.Medium);
            btnShortcut.BorderBrush = BrushFromHex("#D1D5DB");
            btnShortcut.BorderThickness = new Thickness(1);
            btnShortcut.Padding = new Thickness(12, 0, 12, 0);
            btnShortcut.Margin = new Thickness(0, 0, 8, 6);
            btnShortcut.Click += OnCreateShortcutClicked;
            techBtns.Children.Add(btnShortcut);

            techBody.Children.Add(techBtns);
            _techExpander.Content = techBody;
            techCard.Child = _techExpander;
            root.Children.Add(techCard);

            scroller.Content = root;
            Content = scroller;

            // Elapsed timer
            _elapsedWatch = new Stopwatch();
            _elapsedTimer = new DispatcherTimer();
            _elapsedTimer.Interval = TimeSpan.FromSeconds(1);
            _elapsedTimer.Tick += delegate
            {
                TimeSpan ts = _elapsedWatch.Elapsed;
                _progressTimerText.Text = string.Format("{0:00}:{1:00}", (int)ts.TotalMinutes, ts.Seconds);
            };
        }

        private void InitStepViews()
        {
            _stepsPanel.Children.Clear();
            _steps = RepairOrchestrator.CreateInitialSteps();
            _stepIcons = new List<TextBlock>();
            _stepTitles = new List<TextBlock>();
            _stepDetails = new List<TextBlock>();

            foreach (RepairStep s in _steps)
            {
                Grid row = new Grid();
                row.Margin = new Thickness(0, 3.5, 0, 3.5);
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                TextBlock icon = new TextBlock();
                icon.Text = "○";
                icon.FontSize = 13;
                icon.FontWeight = FontWeights.Bold;
                icon.Foreground = BrushFromHex("#9CA3AF");
                icon.HorizontalAlignment = HorizontalAlignment.Center;
                icon.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(icon);

                TextBlock title = new TextBlock();
                title.Text = s.Title;
                title.FontSize = 12.5;
                title.Foreground = BrushFromHex("#4B5563");
                title.VerticalAlignment = VerticalAlignment.Center;
                title.TextWrapping = TextWrapping.Wrap;
                Grid.SetColumn(title, 1);
                row.Children.Add(title);

                TextBlock detail = new TextBlock();
                detail.Text = string.Empty;
                detail.FontSize = 11.5;
                detail.Foreground = BrushFromHex("#6B7280");
                detail.VerticalAlignment = VerticalAlignment.Center;
                detail.Margin = new Thickness(8, 0, 0, 0);
                Grid.SetColumn(detail, 2);
                row.Children.Add(detail);

                _stepIcons.Add(icon);
                _stepTitles.Add(title);
                _stepDetails.Add(detail);
                _stepsPanel.Children.Add(row);
            }
        }

        private void ResetStepViews()
        {
            for (int i = 0; i < _steps.Count; i++)
            {
                UpdateStepView(i, StepStatus.Pending, string.Empty);
            }
        }

        private void UpdateStepView(int index, StepStatus status, string detail)
        {
            if (index < 0 || index >= _stepIcons.Count) return;
            TextBlock icon = _stepIcons[index];
            TextBlock title = _stepTitles[index];
            TextBlock det = _stepDetails[index];

            if (status == StepStatus.Pending)
            {
                icon.Text = "○";
                icon.Foreground = BrushFromHex("#9CA3AF");
                title.Foreground = BrushFromHex("#6B7280");
                title.FontWeight = FontWeights.Normal;
            }
            else if (status == StepStatus.Running)
            {
                icon.Text = "●";
                icon.Foreground = BrushFromHex("#2563EB");
                title.Foreground = BrushFromHex("#111827");
                title.FontWeight = FontWeights.SemiBold;
            }
            else if (status == StepStatus.Success)
            {
                icon.Text = "✓";
                icon.Foreground = BrushFromHex("#16A34A");
                title.Foreground = BrushFromHex("#111827");
                title.FontWeight = FontWeights.Normal;
            }
            else if (status == StepStatus.Warning)
            {
                icon.Text = "!";
                icon.Foreground = BrushFromHex("#D97706");
                title.Foreground = BrushFromHex("#92400E");
                title.FontWeight = FontWeights.Normal;
            }
            else if (status == StepStatus.Failed)
            {
                icon.Text = "✕";
                icon.Foreground = BrushFromHex("#DC2626");
                title.Foreground = BrushFromHex("#991B1B");
                title.FontWeight = FontWeights.Medium;
            }
            else if (status == StepStatus.Skipped)
            {
                icon.Text = "—";
                icon.Foreground = BrushFromHex("#9CA3AF");
                title.Foreground = BrushFromHex("#9CA3AF");
                title.FontWeight = FontWeights.Normal;
            }

            if (detail != null)
            {
                det.Text = detail.Length > 34 ? (detail.Substring(0, 31) + "...") : detail;
            }
        }

        private async void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            await Task.Run(delegate
            {
                NetworkIdentity net = NetworkProfileStore.DetectCurrentNetworkAsync(CancellationToken.None).GetAwaiter().GetResult();
                List<ZapretInstallation> found = ZapretDiscovery.DiscoverAll(false, null);
                Dispatcher.Invoke(delegate
                {
                    _currentNetwork = net;
                    _networkInfoText.Text = "Сеть: " + net.DisplayName;
                    if (found.Count > 0)
                    {
                        string engine = found[0].IsZapretV2 ? " (winws2)" : "";
                        _zapretInfoText.Text = string.Format("Найден zapret: v{0}{1} — {2}", found[0].Version, engine, found[0].RootPath);
                    }
                    else
                    {
                        _zapretInfoText.Text = "Папка zapret пока не распакована (при нажатии «Починить» утилита найдёт архив или скачает свежую версию).";
                    }
                });
            });

            await RunStatusCheckAsync();
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_activeCts != null && !_activeCts.IsCancellationRequested)
            {
                try { _activeCts.Cancel(); } catch { }
            }
        }

        private async Task RunStatusCheckAsync()
        {
            if (_isBusy) return;
            SetBusy(true, false);
            SetHeroState(YouTubeStatus.Checking, "Проверяю YouTube...", "Проверяю интернет, сайт YouTube и загрузку видео.", string.Empty);

            CancellationTokenSource cts = new CancellationTokenSource();
            _activeCts = cts;
            try
            {
                YouTubeCheckResult res = await YouTubeTester.CheckCurrentYouTubeAsync(cts.Token);
                ApplyCheckResultToHero(res);
                AppendLog(string.Format("Проверка: {0} | {1} | метод={2}", res.Status, res.Summary, res.ActiveMethod));
            }
            catch (Exception ex)
            {
                SetHeroState(YouTubeStatus.Broken, "Не удалось проверить", ex.Message, string.Empty);
            }
            finally
            {
                _activeCts = null;
                SetBusy(false, false);
            }
        }

        private void ShowActiveModeBanner(string activeMethod)
        {
            bool isVpn = ProcessRunner.IsProcessRunning("sing-box")
                || (!string.IsNullOrEmpty(activeMethod) && activeMethod.StartsWith("VPN", StringComparison.OrdinalIgnoreCase));

            if (isVpn)
            {
                _bgInfoBanner.Background = BrushFromHex("#F0FDFA");
                _bgInfoBanner.BorderBrush = BrushFromHex("#99F6E4");
                _bgInfoTitle.Foreground = BrushFromHex("#115E59");
                _bgInfoSub.Foreground = BrushFromHex("#0F766E");
                _bgInfoTitle.Text = "Сейчас работает VPN — не закрывайте окно, если скоро будете выключать.";
                _bgInfoSub.Text = "VPN (sing-box) продолжит работать в фоне даже после закрытия окна. Лучше свернуть окно, а когда закончите — нажать «Отключить VPN».";

                _closeBtnIsDisconnectVpn = true;
                _btnCloseApp.Content = "Отключить VPN";
                _btnCloseApp.Background = BrushFromHex("#FEF2F2");
                _btnCloseApp.BorderBrush = BrushFromHex("#FECACA");
                _btnCloseApp.Foreground = BrushFromHex("#B91C1C");
            }
            else if (!string.IsNullOrEmpty(activeMethod) && activeMethod != "Без обхода")
            {
                _bgInfoBanner.Background = BrushFromHex("#F0FDF4");
                _bgInfoBanner.BorderBrush = BrushFromHex("#BBF7D0");
                _bgInfoTitle.Foreground = BrushFromHex("#166534");
                _bgInfoSub.Foreground = BrushFromHex("#15803D");
                _bgInfoTitle.Text = "Окно можно закрыть — всё работает в фоне само.";
                _bgInfoSub.Text = "После перезагрузки компьютера обход включится автоматически. Запускайте эту программу снова, только если YouTube опять перестанет открываться.";

                _closeBtnIsDisconnectVpn = false;
                _btnCloseApp.Content = "Закрыть окно";
                _btnCloseApp.Background = BrushFromHex("#EFF6FF");
                _btnCloseApp.BorderBrush = BrushFromHex("#BFDBFE");
                _btnCloseApp.Foreground = BrushFromHex("#1D4ED8");
            }
            else
            {
                _bgInfoBanner.Background = BrushFromHex("#F0FDF4");
                _bgInfoBanner.BorderBrush = BrushFromHex("#BBF7D0");
                _bgInfoTitle.Foreground = BrushFromHex("#166534");
                _bgInfoSub.Foreground = BrushFromHex("#15803D");
                _bgInfoTitle.Text = "Окно можно закрыть — YouTube работает напрямую.";
                _bgInfoSub.Text = "Никаких дополнительных программ запускать не нужно.";

                _closeBtnIsDisconnectVpn = false;
                _btnCloseApp.Content = "Закрыть окно";
                _btnCloseApp.Background = BrushFromHex("#EFF6FF");
                _btnCloseApp.BorderBrush = BrushFromHex("#BFDBFE");
                _btnCloseApp.Foreground = BrushFromHex("#1D4ED8");
            }

            _btnCloseApp.Visibility = Visibility.Visible;
            _bgInfoBanner.Visibility = Visibility.Visible;
        }

        private void ApplyCheckResultToHero(YouTubeCheckResult res)
        {
            if (res == null) return;
            bool hasKnownProfile = _currentNetwork != null && NetworkProfileStore.FindByNetworkId(_currentNetwork.Id) != null;

            if (res.Status == YouTubeStatus.Working)
            {
                SetHeroState(YouTubeStatus.Working, "YouTube работает", res.Summary, res.ActiveMethod);
                _btnFix.Content = "Проверить и настроить заново";
                _btnOpenYouTube.Visibility = Visibility.Visible;
                ShowActiveModeBanner(res.ActiveMethod);
            }
            else if (res.Status == YouTubeStatus.SlowVideo)
            {
                string sub = hasKnownProfile
                    ? (res.Summary + " Эта сеть уже знакома — сразу попробую прошлую рабочую настройку.")
                    : res.Summary;
                SetHeroState(YouTubeStatus.SlowVideo, "Видео грузится плохо", sub, res.ActiveMethod);
                _btnFix.Content = "Починить YouTube";
                _btnOpenYouTube.Visibility = Visibility.Visible;
                _btnCloseApp.Visibility = Visibility.Collapsed;
                _bgInfoBanner.Visibility = Visibility.Collapsed;
            }
            else if (res.Status == YouTubeStatus.NoInternet)
            {
                SetHeroState(YouTubeStatus.NoInternet, "Нет интернета", "Проверьте кабель, Wi-Fi или перезагрузите роутер.", string.Empty);
                _btnFix.Content = "Повторить проверку";
                _btnOpenYouTube.Visibility = Visibility.Collapsed;
                _btnCloseApp.Visibility = Visibility.Collapsed;
                _bgInfoBanner.Visibility = Visibility.Collapsed;
            }
            else
            {
                string sub = hasKnownProfile
                    ? (res.Summary + " Эта сеть уже знакома — нажмите «Починить YouTube», сразу попробую прошлую рабочую настройку.")
                    : res.Summary;
                SetHeroState(YouTubeStatus.Broken, "YouTube не работает", sub, res.ActiveMethod);
                _btnFix.Content = "Починить YouTube";
                _btnOpenYouTube.Visibility = Visibility.Collapsed;
                _btnCloseApp.Visibility = Visibility.Collapsed;
                _bgInfoBanner.Visibility = Visibility.Collapsed;
            }
        }

        private void SetHeroState(YouTubeStatus status, string title, string subtitle, string method)
        {
            _heroTitle.Text = title;
            _heroSubtitle.Text = subtitle;

            if (!string.IsNullOrEmpty(method) && method != "Без обхода")
            {
                _methodBadgeText.Text = "Способ: " + method;
                _methodBadge.Visibility = Visibility.Visible;
            }
            else
            {
                _methodBadge.Visibility = Visibility.Collapsed;
            }

            if (status == YouTubeStatus.Working)
            {
                _heroIconCircle.Background = BrushFromHex("#DCFCE7");
                _heroIconText.Foreground = BrushFromHex("#16A34A");
                _heroIconText.Text = "✓";
                _heroCard.BorderBrush = BrushFromHex("#BBF7D0");
            }
            else if (status == YouTubeStatus.SlowVideo)
            {
                _heroIconCircle.Background = BrushFromHex("#FEF3C7");
                _heroIconText.Foreground = BrushFromHex("#D97706");
                _heroIconText.Text = "!";
                _heroCard.BorderBrush = BrushFromHex("#FDE68A");
            }
            else if (status == YouTubeStatus.Broken)
            {
                _heroIconCircle.Background = BrushFromHex("#FEE2E2");
                _heroIconText.Foreground = BrushFromHex("#DC2626");
                _heroIconText.Text = "✕";
                _heroCard.BorderBrush = BrushFromHex("#FECACA");
            }
            else if (status == YouTubeStatus.NoInternet)
            {
                _heroIconCircle.Background = BrushFromHex("#E5E7EB");
                _heroIconText.Foreground = BrushFromHex("#4B5563");
                _heroIconText.Text = "○";
                _heroCard.BorderBrush = BrushFromHex("#D1D5DB");
            }
            else
            {
                _heroIconCircle.Background = BrushFromHex("#DBEAFE");
                _heroIconText.Foreground = BrushFromHex("#2563EB");
                _heroIconText.Text = "●";
                _heroCard.BorderBrush = BrushFromHex("#BFDBFE");
                _bgInfoBanner.Visibility = Visibility.Collapsed;
                _btnCloseApp.Visibility = Visibility.Collapsed;
            }
        }

        private async void OnFixClicked(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;

            ResetStepViews();
            _logBox.Clear();
            SetBusy(true, true);
            SetHeroState(YouTubeStatus.Checking, "Идёт автоматическая настройка...", "Не закрывайте окно, программа сама всё проверит и настроит.", string.Empty);

            CancellationTokenSource cts = new CancellationTokenSource();
            _activeCts = cts;

            RepairOutcome outcome = await RepairOrchestrator.RunFullRepairAsync(delegate(RepairProgress p)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (p.HasStepUpdate)
                    {
                        UpdateStepView(p.StepIndex, p.StepStatus, p.StepDetail);
                    }
                    if (!string.IsNullOrEmpty(p.Headline)) _progressHeadline.Text = p.Headline;
                    if (!string.IsNullOrEmpty(p.Subtext)) _progressSubtext.Text = p.Subtext;
                    if (p.Percent >= 0) _progressBar.Value = Math.Max(0, Math.Min(100, p.Percent));
                    if (!string.IsNullOrEmpty(p.LogMessage)) AppendLog(p.LogMessage);
                }));
            }, cts.Token);

            _activeCts = null;
            SetBusy(false, false);

            if (outcome.Cancelled)
            {
                SetHeroState(YouTubeStatus.Unknown, "Настройка остановлена", outcome.Summary, string.Empty);
                _btnFix.Content = "Починить YouTube";
                FinishProgressCard(false, true, "Остановлено", outcome.Summary);
            }
            else if (outcome.NoInternet)
            {
                SetHeroState(YouTubeStatus.NoInternet, "Нет интернета", outcome.Summary, string.Empty);
                FinishProgressCard(false, false, "Нет интернета", outcome.Summary);
            }
            else if (outcome.Success)
            {
                bool isWarn = outcome.FinalCheck != null && outcome.FinalCheck.Status == YouTubeStatus.SlowVideo;
                if (outcome.FinalCheck != null)
                {
                    ApplyCheckResultToHero(outcome.FinalCheck);
                }
                else
                {
                    SetHeroState(YouTubeStatus.Working, "YouTube работает", outcome.Summary, outcome.ActiveDescription);
                    _btnOpenYouTube.Visibility = Visibility.Visible;
                }
                FinishProgressCard(!isWarn, isWarn,
                    isWarn ? "Настройка завершена с замечанием" : "Готово! YouTube работает",
                    outcome.Summary);
                if (outcome.SuggestVpnKey)
                {
                    _vpnExpander.IsExpanded = true;
                }
            }
            else
            {
                SetHeroState(YouTubeStatus.Broken, "Не удалось починить автоматически", outcome.Summary, string.Empty);
                FinishProgressCard(false, false, "Не удалось починить автоматически", outcome.Summary);
                _vpnExpander.IsExpanded = true;
            }

            if (!string.IsNullOrEmpty(outcome.AppliedZapretPath))
            {
                _zapretInfoText.Text = string.Format("Активный zapret: {0} ({1})", outcome.AppliedZapretPath, outcome.AppliedStrategyName);
            }
        }

        private async void OnRecheckClicked(object sender, RoutedEventArgs e)
        {
            await RunStatusCheckAsync();
        }

        private void OnOpenYouTubeClicked(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://www.youtube.com") { UseShellExecute = true });
            }
            catch { }
        }

        private void OnCancelClicked(object sender, RoutedEventArgs e)
        {
            if (_activeCts != null && !_activeCts.IsCancellationRequested)
            {
                _btnCancel.IsEnabled = false;
                _progressHeadline.Text = "Останавливаю...";
                _activeCts.Cancel();
            }
        }

        private async void OnFriendlyResetClicked(object sender, RoutedEventArgs e)
        {
            if (_isBusy)
            {
                MessageBox.Show("Подождите или сначала нажмите «Остановить».", "Помощник YouTube", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            MessageBoxResult confirm = MessageBox.Show(
                "Программа остановит все свои процессы (zapret, ByeDPI, VPN), отключит обход и вернёт обычные настройки интернета Windows, как было до её запуска.\n\nПродолжить?",
                "Вернуть всё как было",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            SetBusy(true, false);
            _progressCard.Visibility = Visibility.Collapsed;
            SetHeroState(YouTubeStatus.Checking, "Возвращаю настройки...", "Останавливаю обход и возвращаю интернет в исходное состояние.", string.Empty);

            try
            {
                await FallbackManager.RollbackAllAsync(delegate(string m)
                {
                    Dispatcher.BeginInvoke(new Action(delegate { AppendLog(m); }));
                }, CancellationToken.None);

                _vpnStatusText.Visibility = Visibility.Collapsed;
                MessageBox.Show("Всё отключено и возвращено в обычное состояние.", "Готово", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось полностью откатить настройки: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetBusy(false, false);
            }

            await RunStatusCheckAsync();
        }

        private VpnRoutingMode GetSelectedVpnRoutingMode()
        {
            if (_vpnModeOnlyYouTube.IsChecked == true) return VpnRoutingMode.OnlyYouTube;
            if (_vpnModeAllTraffic.IsChecked == true) return VpnRoutingMode.AllTraffic;
            return VpnRoutingMode.ForeignOnly;
        }

        private async void OnVpnConnectClicked(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;
            string key = (_vpnKeyBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(key))
            {
                ShowVpnStatus("Сначала вставьте VPN-ключ или ссылку на подписку в поле выше.", true);
                return;
            }

            VpnRoutingMode mode = GetSelectedVpnRoutingMode();
            SetBusy(true, false);
            ShowVpnStatus("Проверяю подключение и настраиваю sing-box, подождите...", false);

            CancellationTokenSource cts = new CancellationTokenSource();
            _activeCts = cts;
            try
            {
                SingBoxConnectResult res = await SingBoxManager.ConnectWithKeyAsync(key, mode, delegate(string m)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        AppendLog(m);
                        ShowVpnStatus(m, false);
                    }));
                }, cts.Token);

                if (res.Success)
                {
                    string modeText = mode == VpnRoutingMode.OnlyYouTube
                        ? "только для YouTube"
                        : (mode == VpnRoutingMode.ForeignOnly ? "зарубежные через VPN, российские напрямую" : "весь интернет через VPN");

                    string activeMethod = YouTubeTester.DescribeActiveBypassMethod();
                    ShowVpnStatus(string.Format("Готово! Подключено: {0} ({1})", res.ServerLabel, modeText), false);
                    SetHeroState(YouTubeStatus.Working, "YouTube работает",
                        string.Format("Подключён VPN ({0}).", modeText),
                        activeMethod);
                    _btnOpenYouTube.Visibility = Visibility.Visible;
                    ShowActiveModeBanner(activeMethod);
                }
                else
                {
                    ShowVpnStatus(res.ErrorMessage, true);
                }
            }
            catch (Exception ex)
            {
                ShowVpnStatus("Ошибка: " + ex.Message, true);
            }
            finally
            {
                _activeCts = null;
                SetBusy(false, false);
            }
        }

        private async void OnVpnDisconnectClicked(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;
            SetBusy(true, false);
            try
            {
                await SingBoxManager.DisconnectAsync(CancellationToken.None);
                ShowVpnStatus("VPN отключён.", false);
                AppendLog("VPN отключён пользователем.");
            }
            finally
            {
                SetBusy(false, false);
            }
            await RunStatusCheckAsync();
        }

        private void ShowVpnStatus(string text, bool isError)
        {
            _vpnStatusText.Text = text;
            _vpnStatusText.Foreground = BrushFromHex(isError ? "#B91C1C" : "#0F766E");
            _vpnStatusText.Visibility = Visibility.Visible;
        }

        private void OnSaveReportClicked(object sender, RoutedEventArgs e)
        {
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string fileName = "YouTubeFixer_report_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".txt";
                string fullPath = System.IO.Path.Combine(desktop, fileName);

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("=== Отчёт Помощник YouTube ===");
                sb.AppendLine("Дата: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("Активный метод: " + YouTubeTester.DescribeActiveBypassMethod());
                sb.AppendLine("ОС: " + Environment.OSVersion.VersionString);
                sb.AppendLine();
                sb.AppendLine("--- Журнал окна ---");
                sb.AppendLine(_logBox.Text);

                if (File.Exists(AppStateStore.LogFile))
                {
                    sb.AppendLine();
                    sb.AppendLine("--- Полный лог последней сессии ---");
                    sb.AppendLine(File.ReadAllText(AppStateStore.LogFile, Encoding.UTF8));
                }

                File.WriteAllText(fullPath, sb.ToString(), Encoding.UTF8);
                MessageBox.Show("Отчёт сохранён на Рабочий стол:\n" + fullPath, "Готово", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось сохранить отчёт: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnCreateShortcutClicked(object sender, RoutedEventArgs e)
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string lnkPath = System.IO.Path.Combine(desktop, "Починить YouTube.lnk");
                string psScript = string.Format(
                    "$ws = New-Object -ComObject WScript.Shell; $sc = $ws.CreateShortcut('{0}'); $sc.TargetPath = '{1}'; $sc.WorkingDirectory = '{2}'; $sc.Save()",
                    lnkPath.Replace("'", "''"),
                    exePath.Replace("'", "''"),
                    System.IO.Path.GetDirectoryName(exePath).Replace("'", "''"));

                ProcessRunner.RunAsync(ProcessRunner.GetPowerShellPath(), "-NoProfile -Command \"" + psScript + "\"", 8000, CancellationToken.None).Wait();
                MessageBox.Show("Ярлык «Починить YouTube» создан на Рабочем столе.", "Готово", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось создать ярлык: " + ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void FinishProgressCard(bool success, bool warning, string finalHeadline, string finalSubtext)
        {
            _spinnerRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            _spinnerCanvas.Visibility = Visibility.Collapsed;
            _progressDoneBadge.Visibility = Visibility.Visible;

            if (success)
            {
                _progressDoneBadge.Background = BrushFromHex("#DCFCE7");
                _progressDoneIcon.Foreground = BrushFromHex("#16A34A");
                _progressDoneIcon.Text = "✓";
                _progressBar.Foreground = BrushFromHex("#16A34A");
            }
            else if (warning)
            {
                _progressDoneBadge.Background = BrushFromHex("#FEF3C7");
                _progressDoneIcon.Foreground = BrushFromHex("#D97706");
                _progressDoneIcon.Text = "!";
                _progressBar.Foreground = BrushFromHex("#D97706");
            }
            else
            {
                _progressDoneBadge.Background = BrushFromHex("#FEE2E2");
                _progressDoneIcon.Foreground = BrushFromHex("#DC2626");
                _progressDoneIcon.Text = "✕";
                _progressBar.Foreground = BrushFromHex("#DC2626");
            }

            _progressHeadline.Text = finalHeadline;
            _progressSubtext.Text = finalSubtext;
            TimeSpan ts = _elapsedWatch.Elapsed;
            _progressTimerText.Text = string.Format("Готово ({0:00}:{1:00})", (int)ts.TotalMinutes, ts.Seconds);

            _btnCancel.Visibility = Visibility.Collapsed;
            _btnHideProgress.Visibility = Visibility.Visible;
        }

        private void SetBusy(bool busy, bool showProgressCard)
        {
            _isBusy = busy;
            _btnFix.IsEnabled = !busy;
            _btnRecheck.IsEnabled = !busy;
            _btnFriendlyReset.IsEnabled = !busy;
            _btnVpnConnect.IsEnabled = !busy;
            _btnVpnDisconnect.IsEnabled = !busy;
            _btnCancel.IsEnabled = true;

            if (showProgressCard)
            {
                _progressCard.Visibility = Visibility.Visible;
                _spinnerCanvas.Visibility = Visibility.Visible;
                _progressDoneBadge.Visibility = Visibility.Collapsed;
                _progressBar.Foreground = BrushFromHex("#2563EB");
                _btnCancel.Visibility = Visibility.Visible;
                _btnHideProgress.Visibility = Visibility.Collapsed;

                _elapsedWatch.Restart();
                _progressTimerText.Text = "00:00";
                _elapsedTimer.Start();

                DoubleAnimation spin = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1));
                spin.RepeatBehavior = RepeatBehavior.Forever;
                _spinnerRotate.BeginAnimation(RotateTransform.AngleProperty, spin);
            }
            else if (!busy)
            {
                _elapsedTimer.Stop();
                _elapsedWatch.Stop();
                _spinnerRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            }
        }

        private void AppendLog(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            string stamped = string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), line);
            _logBox.AppendText(stamped);
            _logBox.ScrollToEnd();
        }

        private static Border CreateCard(Thickness padding)
        {
            Border b = new Border();
            b.Background = Brushes.White;
            b.BorderBrush = BrushFromHex("#E5E7EB");
            b.BorderThickness = new Thickness(1);
            b.CornerRadius = new CornerRadius(14);
            b.Padding = padding;
            return b;
        }

        private static StackPanel CreateExpanderHeader(string title, string subtitle)
        {
            StackPanel sp = new StackPanel();
            sp.Margin = new Thickness(4, 2, 0, 2);
            TextBlock t = new TextBlock();
            t.Text = title;
            t.FontSize = 13.5;
            t.FontWeight = FontWeights.SemiBold;
            t.Foreground = BrushFromHex("#1F2937");
            sp.Children.Add(t);

            TextBlock s = new TextBlock();
            s.Text = subtitle;
            s.FontSize = 11.5;
            s.Foreground = BrushFromHex("#6B7280");
            sp.Children.Add(s);
            return sp;
        }

        private static Button CreateRoundedButton(
            string text,
            string bgHex,
            string hoverHex,
            string fgHex,
            double height,
            double fontSize,
            FontWeight weight)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.Height = height;
            btn.FontSize = fontSize;
            btn.FontWeight = weight;
            btn.Foreground = BrushFromHex(fgHex);
            btn.Background = BrushFromHex(bgHex);
            btn.BorderThickness = new Thickness(0);
            btn.Cursor = Cursors.Hand;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "btnBorder";
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);

            tpl.VisualTree = border;

            Trigger hover = new Trigger();
            hover.Property = UIElement.IsMouseOverProperty;
            hover.Value = true;
            hover.Setters.Add(new Setter(Border.BackgroundProperty, BrushFromHex(hoverHex), "btnBorder"));
            tpl.Triggers.Add(hover);

            Trigger disabled = new Trigger();
            disabled.Property = UIElement.IsEnabledProperty;
            disabled.Value = false;
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55, "btnBorder"));
            tpl.Triggers.Add(disabled);

            btn.Template = tpl;
            return btn;
        }

        private static SolidColorBrush BrushFromHex(string hex)
        {
            return (SolidColorBrush)(new BrushConverter().ConvertFromString(hex));
        }
    }
}
