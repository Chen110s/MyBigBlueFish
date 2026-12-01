using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace BigBlueFish.Windows;

public partial class MainWindow
{
    private const string BatteryPauseNotice = "主人，当前设置为笔记本离电暂停模型，可以在设置里调节哦。";

    private void BuildCompanionContextMenu()
    {
        companionContextMenu = new ContextMenu { PlacementTarget = this, Placement = PlacementMode.MousePoint };
        companionContextMenu.Resources.MergedDictionaries.Add(new ResourceDictionary
        { Source = new Uri("/BigBlueFish;component/Companion/CompanionMenuStyles.xaml", UriKind.Relative) });
        companionContextMenu.Style = (Style)companionContextMenu.FindResource(typeof(ContextMenu));
        companionMenuDismissal = new CompanionMenuDismissal(companionContextMenu);
        TextBlock Icon(string glyph) => new()
        {
            Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16,
            Foreground = new SolidColorBrush(Color.FromRgb(80, 96, 152)),
            VerticalAlignment = VerticalAlignment.Center
        };
        var settings = new MenuItem { Header = "设置" };
        settings.Icon = Icon("\uE713");
        settings.Click += (_, _) => { companionContextMenu.IsOpen = false; OpenCompanionSettings(); };
        var weather = new MenuItem { Header = "天气" };
        weather.Icon = Icon("\uE706");
        weather.Click += async (_, _) => { companionContextMenu.IsOpen = false; await SpeakCompanionWeather(); };
        companionContextMenu.Items.Add(settings);
        companionContextMenu.Items.Add(weather);
        var test = new MenuItem { Header = "吐字测试" };
        test.Icon = Icon("\uE8F2");
        test.Click += async (_, _) => { companionContextMenu.IsOpen = false; await SpeakCompanionTest(); };
        companionContextMenu.Items.Add(test);
        var crawlItem = new MenuItem { Header = "沿屏幕爬一圈" };
        crawlItem.Icon = Icon("\uE805");
        crawlItem.Click += (_, _) => { companionContextMenu.IsOpen = false; ToggleCrawlFromMenu(); };
        companionContextMenu.Items.Add(crawlItem);
        // Panels open after the menu has closed, so they keep the keyboard focus.
        void Later(Action action) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, action);
        var chatItem = new MenuItem { Header = "和鱼鱼聊天" };
        chatItem.Icon = Icon("\uE8BD");
        chatItem.Click += (_, _) =>
        {
            companionContextMenu.IsOpen = false;
            Later(() => { if (!TryOpenChat()) Say(preferences.ChatEnabled ? "鱼鱼现在不方便聊天呢～" : "聊天功能在设置里关掉了哦～"); });
        };
        companionContextMenu.Items.Add(chatItem);
        var whisperItem = new MenuItem { Header = "碎碎念一句" };
        whisperItem.Icon = Icon("\uE76E");
        whisperItem.Click += (_, _) => { companionContextMenu.IsOpen = false; Later(() => { if (Whisper(null)) ScheduleWhisper(DateTime.UtcNow); }); };
        companionContextMenu.Items.Add(whisperItem);
        var taskItem = new MenuItem { Header = "帮我做事…" };
        taskItem.Icon = Icon("\uE945");
        taskItem.Click += (_, _) => { companionContextMenu.IsOpen = false; Later(ShowTaskHelp); };
        companionContextMenu.Items.Add(taskItem);
        var feedItem = new MenuItem { Header = "喂食…" };
        feedItem.Icon = Icon("\uE719");
        feedItem.Click += (_, _) => { companionContextMenu.IsOpen = false; Later(ShowFeedPanel); };
        companionContextMenu.Items.Add(feedItem);
        var playItem = new MenuItem { Header = "陪鱼鱼玩…" };
        playItem.Icon = Icon("\uE7FC");
        playItem.Click += (_, _) => { companionContextMenu.IsOpen = false; Later(ShowPlayPanel); };
        companionContextMenu.Items.Add(playItem);
        var keyMouseItem = new MenuItem { Header = "键鼠陪伴" };
        keyMouseItem.Icon = Icon("\uE765");
        keyMouseItem.Click += (_, _) => { companionContextMenu.IsOpen = false; Later(ToggleKeyMouse); };
        companionContextMenu.Items.Add(keyMouseItem);
        var tttItem = new MenuItem { Header = "井字棋" };
        tttItem.Icon = Icon("\uE8A9");
        tttItem.Click += (_, _) => { companionContextMenu.IsOpen = false; Later(ShowTicTacToe); };
        companionContextMenu.Items.Add(tttItem);
        var focusItem = new MenuItem { Header = $"专注 {preferences.FocusMinutes} 分钟" };
        focusItem.Icon = Icon("\uE916");
        focusItem.Click += (_, _) => { companionContextMenu.IsOpen = false; ToggleFocus(); };
        companionContextMenu.Items.Add(focusItem);
        var remindItem = new MenuItem { Header = "提醒事项…" };
        remindItem.Icon = Icon("\uE823");
        remindItem.Click += (_, _) => { companionContextMenu.IsOpen = false; Later(ShowReminderPanel); };
        companionContextMenu.Items.Add(remindItem);
        string TopmostHeader() => preferences.AlwaysOnTop ? "取消置顶" : "置顶显示";
        string TopmostGlyph() => preferences.AlwaysOnTop ? "\uE77A" : "\uE718";
        var topmostItem = new MenuItem { Header = TopmostHeader() };
        topmostItem.Icon = Icon(TopmostGlyph());
        topmostItem.Click += (_, _) => { companionContextMenu.IsOpen = false; SetAlwaysOnTop(!preferences.AlwaysOnTop, true); };
        companionContextMenu.Items.Add(topmostItem);
        var goldItem = new MenuItem { Header = "招行金价" };
        goldItem.Icon = Icon("\uE9D2");
        goldItem.Click += (_, _) => { companionContextMenu.IsOpen = false; _ = SayGoldNow(); };
        companionContextMenu.Items.Add(goldItem);
        var goldPanelItem = new MenuItem { Header = "金价面板…" };
        goldPanelItem.Icon = Icon("\uE8A5");
        goldPanelItem.Click += (_, _) => { companionContextMenu.IsOpen = false; Later(ShowGoldPanel); };
        companionContextMenu.Items.Add(goldPanelItem);
        var deepSeekItem = new MenuItem { Header = "DeepSeek 网页版…" };
        deepSeekItem.Icon = Icon("\uE774");
        deepSeekItem.Click += (_, _) => { companionContextMenu.IsOpen = false; Later(ShowDeepSeekWeb); };
        companionContextMenu.Items.Add(deepSeekItem);
        var libraryItem = new MenuItem { Header = "动作库…" };
        libraryItem.Icon = Icon("\uE8FD");
        libraryItem.Click += (_, _) => { companionContextMenu.IsOpen = false; Later(ShowActionLibrary); };
        companionContextMenu.Items.Add(libraryItem);
        var hide = new MenuItem { Header = "隐藏桌宠" };
        hide.Icon = Icon("\uE8A7");
        hide.Click += (_, _) => { companionContextMenu.IsOpen = false; HideCompanion(); };
        companionContextMenu.Items.Add(hide);
        companionContextMenu.Opened += (_, _) => { weather.IsEnabled = !PuppetActive; test.IsEnabled = !PuppetActive; };
        companionContextMenu.Opened += (_, _) =>
        {
            crawlItem.Header = CrawlMenuHeader;
            topmostItem.Header = TopmostHeader();
            goldItem.Header = goldQuote is not { } gold ? "招行金价"
                : GoldBankMode && gold.Code == CompanionGoldBank.Code ? $"招行金价 买入 {GoldBankBuy(GoldBankBase(gold)):0.00} · 卖出 {GoldBankSell(GoldBankBase(gold)):0.00}（{gold.UpDown:+0.00;-0.00}）"
                : $"招行金价 {gold.Price:0.00}（{gold.UpDown:+0.00;-0.00}）";
            goldItem.IsEnabled = goldPanelItem.IsEnabled = libraryItem.IsEnabled = deepSeekItem.IsEnabled = !PuppetActive;
            topmostItem.Icon = Icon(TopmostGlyph());
            focusItem.Header = FocusActive ? $"结束专注（还剩 {FocusMinutesLeft} 分钟）" : $"专注 {preferences.FocusMinutes} 分钟";
            remindItem.Header = reminders.Count > 0 ? $"提醒事项（{reminders.Count}）…" : "提醒事项…";
            feedItem.Header = $"喂食…（饱腹 {Fullness():0}）";
            playItem.Header = SeekActive ? "陪鱼鱼玩…（捉迷藏中）" : $"陪鱼鱼玩…（精力 {Energy():0}）";
            tttItem.Header = tttGame != null ? "井字棋（下棋中）" : "井字棋";
            keyMouseItem.Header = KeyMouseActive ? "关闭键鼠陪伴" : "键鼠陪伴（跟着键盘鼠标动）";
            keyMouseItem.IsEnabled = !PuppetActive && (KeyMouseActive || KeyMouseAvailable);
            crawlItem.IsEnabled = !PuppetActive && !KeyMouseActive;
            foreach (var item in new[] { chatItem, feedItem, playItem, tttItem, focusItem, remindItem }) item.IsEnabled = !PuppetActive;
        };
    }

    private async Task SpeakCompanionWeather()
    {
        if (PuppetActive || weatherRequestPending || companionClosed || exitAnimation) return;
        if (!brain.ModelAvailable) { OpenModelInstaller(); return; }
        if (hiddenByUser || fullscreenHidden) RestoreCompanion();
        if (!preferences.ModelEnabled)
        {
            ShowCompanionNotice("主人，请先在设置里启用本地大模型，再来查看天气吧～");
            return;
        }
        if (!brain.CanRunOnCurrentPower)
        {
            ShowCompanionNotice(BatteryPauseNotice, true);
            return;
        }
        InvalidateSpeechRequests();
        weatherRequestPending = true;
        long version = speechRequestVersion;
        string regionCode = preferences.WeatherRegionCode;
        try
        {
            ShowCompanionNotice("主人，正在查看" + CompanionRegions.FullName(CompanionRegions.District(regionCode)) + "的天气～");
            // Let an in-flight warm-up or utterance finish; automatic speech yields to this request.
            var deadline = DateTime.UtcNow.AddSeconds(100);
            while (brain.Busy && DateTime.UtcNow < deadline && !companionClosed && brain.CanRunOnCurrentPower)
                await Task.Delay(100);
            if (version != speechRequestVersion || companionClosed || !preferences.ModelEnabled || !brain.CanRunOnCurrentPower || regionCode != preferences.WeatherRegionCode)
                return;
            if (brain.Busy) { ShowCompanionNotice("主人，模型暂时还在忙，请稍后再试一下～"); return; }
            BeginModelSpeech();
            string text;
            try
            {
                text = await brain.GenerateWeather(partial => ShowCompanionPartial(partial, version));
            }
            finally
            {
                if (version == speechRequestVersion) EndModelSpeech();
            }
            if (version == speechRequestVersion && !companionClosed && !hiddenByUser && !fullscreenHidden && preferences.ModelEnabled
                && brain.CanRunOnCurrentPower && regionCode == preferences.WeatherRegionCode)
            {
                if (text.Length > 0) { FinishCompanionPartial(text); }
                else ShowCompanionNotice("主人，" + brain.Status + "。");
            }
        }
        finally
        {
            if (version == speechRequestVersion) {
                weatherRequestPending = false;
                nextSpeech = DateTime.UtcNow.Add(preferences.NextSpeechDelay(companionRandom));
            }
        }
    }

    private Task SpeakCompanionTest()
    {
        if (PuppetActive || companionClosed || exitAnimation) return Task.CompletedTask;
        if (hiddenByUser || fullscreenHidden) RestoreCompanion();
        if (!preferences.ModelEnabled)
        {
            ShowCompanionNotice("主人，当前设置暂停了模型，请启用模型并确认供电设置后再测试～");
            return Task.CompletedTask;
        }
        if (!brain.CanRunOnCurrentPower)
        {
            ShowCompanionNotice(BatteryPauseNotice, true);
            return Task.CompletedTask;
        }
        // A test directly enters the same single handler used when the ordinary
        // speech countdown reaches zero.
        speechForegroundOverride = CompanionNative.ResolveSpeechForeground(CompanionNative.GetForegroundWindow(), lastExternalForeground);
        return SpeechCountdownZeroAsync();
    }

    private void AddCompanionRegionSelectors(Panel panel)
    {
        panel.Children.Add(new TextBlock { Text = "天气地点", Margin = new Thickness(0, 10, 0, 4) });
        var grid = new Grid();
        for (int i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        ComboBox Selector(string name, string caption, int column)
        {
            var columnPanel = new StackPanel { Margin = new Thickness(column == 0 ? 0 : 6, 0, 0, 0) };
            columnPanel.Children.Add(new TextBlock { Text = caption, FontSize = 12, Margin = new Thickness(0, 0, 0, 4) });
            var combo = new ComboBox { Name = name, DisplayMemberPath = "Name", SelectedValuePath = "Code", MinHeight = 30 };
            System.Windows.Automation.AutomationProperties.SetName(combo, caption);
            columnPanel.Children.Add(combo);
            Grid.SetColumn(columnPanel, column);
            grid.Children.Add(columnPanel);
            return combo;
        }
        var province = Selector("WeatherProvince", "省 / 自治区 / 直辖市", 0);
        var city = Selector("WeatherCity", "市 / 州", 1);
        var district = Selector("WeatherDistrict", "县 / 区", 2);
        var selected = CompanionRegions.District(preferences.WeatherRegionCode);
        var selectedCity = CompanionRegions.Parent(selected);
        province.ItemsSource = CompanionRegions.Children("0");
        province.SelectedValue = selectedCity.ParentCode;
        city.ItemsSource = CompanionRegions.Children(selectedCity.ParentCode);
        city.SelectedValue = selectedCity.Code;
        district.ItemsSource = CompanionRegions.Children(selectedCity.Code);
        district.SelectedValue = selected.Code;
        bool changing = false;
        void SaveRegion()
        {
            if (district.SelectedItem is not CompanionRegion region) return;
            if (preferences.WeatherRegionCode != region.Code) InvalidateSpeechRequests();
            preferences.WeatherRegionCode = region.Code;
            brain.WeatherRegionCode = region.Code;
            SaveCompanion();
        }
        province.SelectionChanged += (_, _) =>
        {
            if (changing || province.SelectedItem is not CompanionRegion region) return;
            changing = true;
            city.ItemsSource = CompanionRegions.Children(region.Code);
            city.SelectedIndex = 0;
            district.ItemsSource = city.SelectedItem is CompanionRegion c ? CompanionRegions.Children(c.Code) : Array.Empty<CompanionRegion>();
            district.SelectedIndex = 0;
            changing = false;
            SaveRegion();
        };
        city.SelectionChanged += (_, _) =>
        {
            if (changing || city.SelectedItem is not CompanionRegion region) return;
            changing = true;
            district.ItemsSource = CompanionRegions.Children(region.Code);
            district.SelectedIndex = 0;
            changing = false;
            SaveRegion();
        };
        district.SelectionChanged += (_, _) => { if (!changing) SaveRegion(); };
        panel.Children.Add(grid);
        panel.Children.Add(new TextBlock { Text = "天气来自 Open-Meteo，按所选区县中心附近估算。", FontSize = 11,
            Foreground = System.Windows.Media.Brushes.SlateGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 4) });
    }
}
