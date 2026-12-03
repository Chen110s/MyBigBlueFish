using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BigBlueFish.Windows;

// Settings page「互动与关怀」.
public partial class MainWindow
{
    private void AddCareSettings(StackPanel page)
    {
        var blue = new SolidColorBrush(Color.FromRgb(53, 76, 129));
        void Section(string title) => page.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.Bold,
            Foreground = blue, Margin = new Thickness(0, page.Children.Count > 1 ? 18 : 0, 0, 6) });
        void Note(string text) => page.Children.Add(new TextBlock { Text = text, FontSize = 11, Foreground = Brushes.SlateGray,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        CheckBox Toggle(string label, bool value, Action<bool> change, Panel? target = null)
        {
            var box = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0, 6, 0, 6), VerticalAlignment = VerticalAlignment.Center };
            box.Click += (_, _) => { change(box.IsChecked == true); SaveCompanion(); };
            (target ?? page).Children.Add(box);
            return box;
        }
        ComboBox Minutes(int[] options, int current, Action<int> change, string suffix = " 分钟")
        {
            var combo = new ComboBox { MinWidth = 96, Margin = new Thickness(10, 2, 0, 2), VerticalAlignment = VerticalAlignment.Center };
            foreach (var option in options) combo.Items.Add(option + suffix);
            int nearest = Array.IndexOf(options, options.OrderBy(o => Math.Abs(o - current)).First());
            combo.SelectedIndex = nearest;
            combo.SelectionChanged += (_, _) => { if (combo.SelectedIndex >= 0) { change(options[combo.SelectedIndex]); SaveCompanion(); } };
            return combo;
        }
        void ToggleWithMinutes(string label, bool value, Action<bool> change, int[] options, int current, Action<int> changeMinutes)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            Toggle(label, value, change, row);
            row.Children.Add(Minutes(options, current, changeMinutes));
            page.Children.Add(row);
        }

        // ---- bond
        Section("鱼鱼的心意");
        bond.RollDay(DateTime.Now);
        page.Children.Add(new TextBlock { Text = $"好感度 {bond.Affection:0}/100 · {bond.Level} · 现在的心情：{CurrentMood}", Margin = new Thickness(0, 0, 0, 6) });
        page.Children.Add(new ProgressBar { Minimum = 0, Maximum = 100, Value = bond.Affection, Height = 10, Margin = new Thickness(0, 0, 0, 6),
            Foreground = new SolidColorBrush(Color.FromRgb(96, 132, 214)) });
        Note($"今天：摸头 {bond.Pats} 次 · 喂食 {bond.Feeds} 次 · 陪玩 {bond.Plays} 次 · 聊天 {bond.Chats} 句 · 专注 {bond.Focus} 轮 · 一共陪伴了 {bond.CompanionMinutes / 60:0.#} 小时"
            + (string.IsNullOrWhiteSpace(bond.Nickname) ? "" : $" · 鱼鱼叫你「{bond.Nickname}」"));
        Note($"饱腹 {Fullness():0}/100（{FullnessWord(Fullness())}）· 精力 {Energy():0}/100（{EnergyWord(Energy())}）· 今天猜拳 鱼鱼赢 {bond.RpsWins} 局、主人赢 {bond.RpsLosses} 局"
            + $" · 今天井字棋 鱼鱼赢 {bond.TttWins}、主人赢 {bond.TttLosses}、和棋 {bond.TttDraws}（一共 {bond.TttWinsAll} / {bond.TttLossesAll} / {bond.TttDrawsAll}）"
            + $" · 今天五子棋 鱼鱼赢 {bond.GomokuWins}、主人赢 {bond.GomokuLosses}、和棋 {bond.GomokuDraws}（一共 {bond.GomokuWinsAll} / {bond.GomokuLossesAll} / {bond.GomokuDrawsAll}）"
            + $" · 今天象棋 鱼鱼赢 {bond.XiangqiWins}、主人赢 {bond.XiangqiLosses}、和棋 {bond.XiangqiDraws}（一共 {bond.XiangqiWinsAll} / {bond.XiangqiLossesAll} / {bond.XiangqiDrawsAll}）");
        // growing up: an egg, then 1 % a minute from the smallest size to 100 %
        Note(GrowthText());
        var restart = BigBlueFish.Deployment.ModernUI.Button("重新从蛋开始", () =>
        {
            if (EggActive) return;
            var owner = companionSettings as Window;
            var answer = owner != null
                ? MessageBox.Show(owner, "鱼鱼会变回一颗蛋（饱腹清零），喂饱后重新孵出来、从最小开始长大。好感度、记忆、提醒等都不变。确定吗？", "重新从蛋开始", MessageBoxButton.YesNo, MessageBoxImage.Question)
                : MessageBox.Show("鱼鱼会变回一颗蛋（饱腹清零），喂饱后重新孵出来、从最小开始长大。好感度、记忆、提醒等都不变。确定吗？", "重新从蛋开始", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Yes) RestartAsEgg();
        });
        restart.HorizontalAlignment = HorizontalAlignment.Left;
        restart.Margin = new Thickness(0, 2, 0, 8);
        restart.IsEnabled = !EggActive;
        page.Children.Add(restart);
        Note("摸头：鼠标在鱼鱼头上来回轻轻划几下；连续戳她会生气哦。右键菜单可以喂食、陪她玩、聊天、专注和设置提醒；喂食面板里的食物也可以直接拖到鱼鱼身上。");

        // ---- feeding & play
        Section("吃饭与玩耍");
        Toggle("饭点要饭：早 / 中 / 晚饭时间肚子饿了，她会来问你要吃的", preferences.MealRequests, v => preferences.MealRequests = v);
        Toggle("偷吃：饿坏了又没人喂时，她会偷偷吃零食（点她就能抓个正着）", preferences.Sneaking, v => preferences.Sneaking = v);
        Toggle("主动找你玩：你空闲时，她偶尔会拿着玩具来邀请你一起玩，或者找你下井字棋、五子棋、象棋", preferences.PlayInvites, v => preferences.PlayInvites = v);
        var tttRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
        tttRow.Children.Add(new TextBlock { Text = "井字棋难度", VerticalAlignment = VerticalAlignment.Center });
        var tttLevel = new ComboBox { MinWidth = 96, Margin = new Thickness(10, 2, 0, 2), VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(tttLevel, "井字棋难度");
        foreach (var name in CompanionTicTacToe.Levels) tttLevel.Items.Add(name);
        tttLevel.SelectedIndex = preferences.TicTacToeLevel;
        tttLevel.SelectionChanged += (_, _) => { if (tttLevel.SelectedIndex >= 0) { preferences.TicTacToeLevel = tttLevel.SelectedIndex; SaveCompanion(); } };
        tttRow.Children.Add(tttLevel);
        tttRow.Children.Add(new TextBlock { Text = "五子棋难度", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0) });
        var gomokuLevel = new ComboBox { MinWidth = 96, Margin = new Thickness(10, 2, 0, 2), VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(gomokuLevel, "五子棋难度");
        foreach (var name in CompanionGomoku.Levels) gomokuLevel.Items.Add(name);
        gomokuLevel.SelectedIndex = preferences.GomokuLevel;
        gomokuLevel.SelectionChanged += (_, _) => { if (gomokuLevel.SelectedIndex >= 0) { preferences.GomokuLevel = gomokuLevel.SelectedIndex; SaveCompanion(); } };
        tttRow.Children.Add(gomokuLevel);
        page.Children.Add(tttRow);
        var xiangqiRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        xiangqiRow.Children.Add(new TextBlock { Text = "象棋难度", VerticalAlignment = VerticalAlignment.Center });
        var xiangqiLevel = new ComboBox { MinWidth = 96, Margin = new Thickness(10, 2, 0, 2), VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(xiangqiLevel, "象棋难度");
        foreach (var name in CompanionXiangqi.Levels) xiangqiLevel.Items.Add(name);
        xiangqiLevel.SelectedIndex = preferences.XiangqiLevel;
        xiangqiLevel.SelectionChanged += (_, _) => { if (xiangqiLevel.SelectedIndex >= 0) { preferences.XiangqiLevel = xiangqiLevel.SelectedIndex; SaveCompanion(); } };
        xiangqiRow.Children.Add(xiangqiLevel);
        page.Children.Add(xiangqiRow);
        Note("饱腹每小时下降 8 点，精力每小时恢复 15 点。她有自己的口味：最爱的食物标着 ♥，同一样吃多了会腻；节日当天有应景美食。"
            + "玩耍：玩具、看她表演（魔术、跳舞、乐器，演完可以鼓掌或喊「再来一个」）、猜拳、捉迷藏（她藏到屏幕某条边外，鼠标移到边上找她）、井字棋（先猜拳定先手；让着你常常走漏，认真偶尔失误、能赢她，绝不输最多和棋；"
            + "右键菜单「小游戏 → 井字棋」或聊天里说「来下井字棋」就能开一局）、五子棋（15×15，先猜拳，赢的执黑先下；入门常常走漏，认真会堵会攻，高手会算连续冲四；"
            + "右键菜单「小游戏 → 五子棋」或聊天里说「来下五子棋」）、象棋（先猜拳，赢的执红先走；入门看两步、常走次一点的棋，认真看三步，高手想得最久；"
            + "右键菜单「小游戏 → 象棋」或聊天里说「来下象棋」）。");

        // ---- chat & memory
        Section("聊天与记忆");
        Toggle("双击鱼鱼可以和她聊天（联网时用联网模型，连不上用本地模型；本地模型的内容不上传）", preferences.ChatEnabled, v => { preferences.ChatEnabled = v; if (!v) chatWindow?.Close(); });
        AddNetChatSettings(page, Note); // 联网聊天: DeepSeek API key, model, persona
        Toggle("记住聊过的内容（只保存在本机，会像人一样慢慢淡忘、记混）", preferences.MemoryEnabled, v => preferences.MemoryEnabled = v);
        var memoryInfo = new TextBlock { FontSize = 11, Foreground = Brushes.SlateGray, Margin = new Thickness(0, 0, 0, 6),
            Text = $"鱼鱼现在记得 {memory?.Count ?? 0} 段对话的印象。聊得越重要、被提起得越多的事，记得越久。" };
        page.Children.Add(memoryInfo);
        var forget = BigBlueFish.Deployment.ModernUI.Button("让鱼鱼忘掉所有聊天记忆", () =>
        {
            if (BigBlueFish.Deployment.ModernUI.Choice(companionSettings, "忘掉聊天记忆", "鱼鱼会忘掉以前聊过的所有内容（好感度和称呼会保留）。确定吗？", "忘掉吧", "再想想") != 0) return;
            memory?.Clear();
            chatSession.Clear();
            memoryInfo.Text = "鱼鱼现在记得 0 段对话的印象。";
        });
        forget.HorizontalAlignment = HorizontalAlignment.Left;
        page.Children.Add(forget);
        AddChatLogSettings(page, Note); // 聊天记录 and DeepSeek 网页版

        // ---- 碎碎念, memes, work status (from dsh-pet)
        AddDshPetCareSettings(page, Section, Note, (label, value, change) => Toggle(label, value, change));

        // ---- 帮我做事: commands in the chat box
        AddTaskSettings(page, Section, Note, (label, value, change) => Toggle(label, value, change));

        // ---- care
        Section("关怀提醒");
        ToggleWithMinutes("久坐提醒：连续使用电脑", preferences.SitReminder, v => preferences.SitReminder = v,
            [30, 45, 50, 60, 90], preferences.SitMinutes, m => { preferences.SitMinutes = m; sitActiveSeconds = 0; });
        ToggleWithMinutes("喝水提醒：每隔", preferences.WaterReminder, v => preferences.WaterReminder = v,
            [30, 45, 60, 90, 120], preferences.WaterMinutes, m => { preferences.WaterMinutes = m; waterActiveSeconds = 0; });
        ToggleWithMinutes("护眼提醒：每隔", preferences.EyeReminder, v => preferences.EyeReminder = v,
            [20, 30, 45, 60], preferences.EyeMinutes, m => { preferences.EyeMinutes = m; eyeActiveSeconds = 0; });
        Toggle("深夜（23:30 以后）还在用电脑时，催主人睡觉", preferences.BedtimeReminder, v => preferences.BedtimeReminder = v);
        Toggle("离开电脑 10 分钟以上回来时，迎接主人", preferences.WelcomeBack, v => preferences.WelcomeBack = v);
        Note("离开电脑 5 分钟以上会自动算作休息，久坐和护眼计时重新开始；专注期间提醒会等专注结束。");

        // ---- focus
        Section("番茄钟");
        var focusRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
        focusRow.Children.Add(new TextBlock { Text = "专注", VerticalAlignment = VerticalAlignment.Center });
        focusRow.Children.Add(Minutes([15, 20, 25, 30, 45, 50, 60], preferences.FocusMinutes, m => preferences.FocusMinutes = m));
        focusRow.Children.Add(new TextBlock { Text = "休息", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0) });
        focusRow.Children.Add(Minutes([3, 5, 10, 15], preferences.BreakMinutes, m => preferences.BreakMinutes = m));
        page.Children.Add(focusRow);
        Note("右键鱼鱼「专注」开始。专注时鱼鱼安静陪着，不爬行、不说话；结束时会叫你休息。");

        // ---- games
        Section("游戏陪玩");
        Toggle("玩游戏时陪着主人：全屏也不躲起来、偶尔加油", preferences.GameCompanion, v =>
        {
            preferences.GameCompanion = v;
            UpdateCompanionVisibility();
        });
#if COMPANION_OCR
        Toggle("识别其他游戏里的「胜利 / 失败」画面并做出反应（实验：每 15 秒在本机截图识别文字，可能略微影响帧率）",
            preferences.GameScreenReactions, v => preferences.GameScreenReactions = v);
#endif
        page.Children.Add(new TextBlock { Text = "额外的游戏（进程名或安装目录关键字，用逗号分隔）", Margin = new Thickness(0, 8, 0, 4) });
        var extra = new TextBox { Text = preferences.ExtraGames, MinHeight = 28, Padding = new Thickness(4, 3, 4, 3) };
        extra.LostFocus += (_, _) => { preferences.ExtraGames = extra.Text.Length > 500 ? extra.Text[..500] : extra.Text; SaveCompanion(); };
        page.Children.Add(extra);
        Note((gameActive ? $"正在陪主人玩《{gameName}》。" : "已内置 Steam、Epic、WeGame、米哈游、暴雪、Riot 等平台的常见游戏；游戏中鱼鱼不会调用模型，避免占用显卡。")
            + "游戏在前台时，鼠标点击总会穿过鱼鱼和她的气泡，不会挡住操作（切到游戏立即生效）；游戏中的提醒气泡 15 秒后自动收起。");

        // ---- Delta Force
        AddDeltaForceSettings(page, Section, Note, (label, value, change) => Toggle(label, value, change));

        // ---- CMB gold price
        AddGoldSettings(page, Section, Note, (label, value, change) => Toggle(label, value, change));
    }
}
