using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Gmk = BigBlueFish.Windows.CompanionGomoku;

namespace BigBlueFish.Windows;

// 五子棋 in a panel beside her, like 井字棋: rock-paper-scissors decides who starts and the one who starts plays black. She
// thinks a moment (the search runs off the UI thread), comments now and then (a four of hers, a four of yours she blocks, a
// four of yours) and reacts to the result. While the board is open she stays where she is and keeps her chatter to herself.
// Opened from the play panel, the context menu, the chat (「下五子棋」) or her invitation.
public partial class MainWindow
{
    private const int GomokuCost = 5;

    private sealed class GomokuGame
    {
        public readonly int[] Board = new int[Gmk.Cells];
        public bool Started, Over, HerTurn, OwnerBlack;
        public int Moves, Last = -1;
        public int[]? Line;
        public DispatcherTimer? Timer;
    }

    private GomokuGame? gomokuGame;

    private void ShowGomoku()
    {
        if (gomokuGame != null && petPanel is { IsVisible: true } open) { open.Activate(); return; }
        if (!PlayReady(GomokuCost)) return;
        chatWindow?.Close();
        const double step = 26, margin = 15;
        double size = margin * 2 + step * (Gmk.Size - 1);
        var muted = Brushes.SlateGray;
        var body = new StackPanel();

        var score = new TextBlock { Foreground = muted, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        void Score()
        {
            bond.RollDay(DateTime.Now);
            score.Text = $"今天：鱼鱼赢 {bond.GomokuWins} · 主人赢 {bond.GomokuLosses} · 和棋 {bond.GomokuDraws}";
            score.ToolTip = $"一共：鱼鱼赢 {bond.GomokuWinsAll} · 主人赢 {bond.GomokuLossesAll} · 和棋 {bond.GomokuDrawsAll}";
        }
        Score();
        body.Children.Add(score);

        var levelRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        levelRow.Children.Add(new TextBlock { Text = "难度", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        var level = new ComboBox { MinWidth = 100, VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "入门：常常走漏 · 认真：会堵会攻 · 高手：会算连续冲四，也多看一步（换了马上生效）" };
        System.Windows.Automation.AutomationProperties.SetName(level, "五子棋难度");
        foreach (var name in Gmk.Levels) level.Items.Add(name);
        level.SelectedIndex = preferences.GomokuLevel;
        level.SelectionChanged += (_, _) => { if (level.SelectedIndex >= 0) { preferences.GomokuLevel = level.SelectedIndex; SaveCompanion(); } };
        levelRow.Children.Add(level);
        body.Children.Add(levelRow);

        var status = new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };
        body.Children.Add(status);
        var rps = new WrapPanel();
        body.Children.Add(rps);

        var canvas = new Canvas { Width = size, Height = size, Background = new SolidColorBrush(Color.FromRgb(240, 214, 160)), Cursor = Cursors.Hand,
            ClipToBounds = true };
        var boardFrame = new Border { Child = canvas, CornerRadius = new CornerRadius(6), BorderBrush = new SolidColorBrush(Color.FromRgb(196, 160, 100)),
            BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 2) };
        System.Windows.Automation.AutomationProperties.SetName(canvas, "五子棋棋盘");
        body.Children.Add(boardFrame);

        Window? panel = null;
        GomokuGame game = null!;
        var end = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
        body.Children.Add(end); // its buttons come once the board is ready
        body.Children.Add(new TextBlock { Text = "先下的是黑子。横、竖、斜连成五个（或更多）就赢，没有禁手。", Foreground = muted, FontSize = 11,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });

        // the grid, drawn once
        var gridLines = new SolidColorBrush(Color.FromRgb(140, 104, 56));
        for (int i = 0; i < Gmk.Size; i++)
        {
            double at = margin + i * step;
            canvas.Children.Add(new Line { X1 = margin, X2 = size - margin, Y1 = at, Y2 = at, Stroke = gridLines, StrokeThickness = i is 0 or Gmk.Size - 1 ? 1.4 : .8 });
            canvas.Children.Add(new Line { X1 = at, X2 = at, Y1 = margin, Y2 = size - margin, Stroke = gridLines, StrokeThickness = i is 0 or Gmk.Size - 1 ? 1.4 : .8 });
        }
        foreach (var (r, c) in new[] { (3, 3), (3, 11), (7, 7), (11, 3), (11, 11) })
        {
            var star = new Ellipse { Width = 6, Height = 6, Fill = gridLines };
            Canvas.SetLeft(star, margin + c * step - 3);
            Canvas.SetTop(star, margin + r * step - 3);
            canvas.Children.Add(star);
        }
        var stones = new Canvas { IsHitTestVisible = false };
        canvas.Children.Add(stones);
        var ghost = new Ellipse { Width = 22, Height = 22, Opacity = .35, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        canvas.Children.Add(ghost);

        Brush Stone(bool black) => black
            ? new RadialGradientBrush(Color.FromRgb(110, 110, 118), Color.FromRgb(18, 18, 24)) { GradientOrigin = new Point(.35, .3) }
            : new RadialGradientBrush(Color.FromRgb(255, 255, 255), Color.FromRgb(214, 218, 226)) { GradientOrigin = new Point(.35, .3) };
        bool IsBlack(int who) => who == Gmk.Owner ? game.OwnerBlack : !game.OwnerBlack;

        void Render()
        {
            stones.Children.Clear();
            for (int i = 0; i < Gmk.Cells; i++)
            {
                int who = game.Board[i];
                if (who == Gmk.Empty) continue;
                bool black = IsBlack(who);
                var stone = new Ellipse { Width = 22, Height = 22, Fill = Stone(black), Stroke = black ? null : new SolidColorBrush(Color.FromRgb(160, 160, 168)), StrokeThickness = .8 };
                Canvas.SetLeft(stone, margin + i % Gmk.Size * step - 11);
                Canvas.SetTop(stone, margin + i / Gmk.Size * step - 11);
                stones.Children.Add(stone);
            }
            if (game.Last >= 0)
            {
                var mark = new Ellipse { Width = 6, Height = 6, Fill = new SolidColorBrush(Color.FromRgb(220, 60, 60)) };
                Canvas.SetLeft(mark, margin + game.Last % Gmk.Size * step - 3);
                Canvas.SetTop(mark, margin + game.Last / Gmk.Size * step - 3);
                stones.Children.Add(mark);
            }
            if (game.Line is { Length: >= 2 } line)
                stones.Children.Add(new Line { X1 = margin + line[0] % Gmk.Size * step, Y1 = margin + line[0] / Gmk.Size * step,
                    X2 = margin + line[^1] % Gmk.Size * step, Y2 = margin + line[^1] / Gmk.Size * step,
                    Stroke = new SolidColorBrush(Color.FromArgb(200, 220, 60, 60)), StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            canvas.Opacity = game.Started ? 1 : .6;
            canvas.Cursor = game.Started && !game.Over && !game.HerTurn ? Cursors.Hand : Cursors.Arrow;
        }

        int CellAt(Point p)
        {
            int c = (int)Math.Round((p.X - margin) / step), r = (int)Math.Round((p.Y - margin) / step);
            if (r < 0 || r >= Gmk.Size || c < 0 || c >= Gmk.Size) return -1;
            double dx = p.X - (margin + c * step), dy = p.Y - (margin + r * step);
            return dx * dx + dy * dy <= step * step * .25 ? Gmk.Cell(r, c) : -1;
        }

        void NewRound(bool first = false)
        {
            if (!first && !PlayReady(GomokuCost)) { status.Text = "鱼鱼累了，先休息一下吧～"; return; }
            game?.Timer?.Stop();
            game = gomokuGame = new GomokuGame();
            status.Text = "先猜拳，赢的先下（执黑）！";
            rps.Visibility = Visibility.Visible;
            end.Visibility = Visibility.Collapsed;
            Render();
        }

        void Rps(int mine)
        {
            if (game.Started) return;
            int hers = companionRandom.Next(3);
            if (hers == mine)
            {
                status.Text = $"都出了{Hands[mine]}！再来～";
                Say($"都出了{Hands[mine]}！心有灵犀～再来！");
                return;
            }
            bool herFirst = (hers + 1) % 3 == mine; // 0 石头 beats 1 剪刀 beats 2 布 beats 0 石头
            game.Started = true;
            game.OwnerBlack = !herFirst;
            rps.Visibility = Visibility.Collapsed;
            SpendPlay(GomokuCost, counted: false);
            PlayClip("下五子棋", "Gomoku"); // she sits down at the board
            Say($"你出{Hands[mine]}，鱼鱼出{Hands[hers]}——" + (herFirst ? "鱼鱼执黑先下！" : "主人执黑先下～"));
            if (herFirst) HerTurnSoon();
            else { status.Text = "轮到主人（黑子）"; Render(); }
        }

        string OwnerColor() => game.OwnerBlack ? "黑子" : "白子";

        void HerTurnSoon()
        {
            game.HerTurn = true;
            Render();
            status.Text = "鱼鱼在想……";
            var current = game;
            var timer = game.Timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450 + companionRandom.Next(600)) };
            timer.Tick += async (_, _) =>
            {
                timer.Stop();
                if (current != game || gomokuGame != current || current.Over) return;
                var copy = (int[])current.Board.Clone();
                int lvl = preferences.GomokuLevel, seed = companionRandom.Next();
                int cell = await Task.Run(() => Gmk.Choose(copy, lvl, new Random(seed)));
                if (current == game && gomokuGame == current && !current.Over) HerMove(cell);
            };
            timer.Start();
        }

        void HerMove(int cell)
        {
            var board = game.Board;
            game.HerTurn = false;
            if (cell < 0 || board[cell] != Gmk.Empty) { Finish(-1); return; }
            int ownerFoursBefore = Gmk.FivePoints(board, Gmk.Owner).Count;
            bool ownerThreeBefore = ownerFoursBefore == 0 && Gmk.HasOpenThree(board, Gmk.Owner);
            board[cell] = Gmk.Her;
            game.Moves++;
            game.Last = cell;
            if (Finish(cell)) return;
            status.Text = $"轮到主人（{OwnerColor()}）";
            Render();
            int herFours = Gmk.FivePoints(board, Gmk.Her).Count;
            string? remark = null;
            if (herFours >= 2) remark = Pick(new[] { "嘿嘿，活四！主人两头都堵不住啦～", "两边都能连五哦，看主人怎么办～" });
            else if (ownerFoursBefore > 0) remark = Pick(new[] { "想连五？被鱼鱼堵住啦～", "好险好险……这里鱼鱼早就看到了！" });
            else if (herFours == 1) remark = Pick(new[] { "鱼鱼冲四！主人快堵～", "注意注意，鱼鱼要连五啦！" });
            else if (ownerThreeBefore && !Gmk.HasOpenThree(board, Gmk.Owner)) remark = Pick(new[] { "这条活三先给主人拦下来～", "嘿！想连起来？没那么容易～" });
            if (remark != null && companionRandom.NextDouble() < .7) Say(remark);
        }

        void OwnerMove(int cell)
        {
            if (cell < 0 || !game.Started || game.Over || game.HerTurn || game.Board[cell] != Gmk.Empty) return;
            bool herFour = Gmk.FivePoints(game.Board, Gmk.Her).Count > 0;
            game.Board[cell] = Gmk.Owner;
            game.Moves++;
            game.Last = cell;
            ghost.Visibility = Visibility.Collapsed;
            NoteInteraction();
            if (Finish(cell)) return;
            if (herFour && Gmk.FivePoints(game.Board, Gmk.Her).Count == 0 && companionRandom.NextDouble() < .6)
                Say(Pick(new[] { "啊！被主人看穿了……", "哼，堵得真准！" }));
            else if (Gmk.FivePoints(game.Board, Gmk.Owner).Count > 0 && companionRandom.NextDouble() < .5)
                Say(Pick(new[] { "主人冲四了！鱼鱼得赶紧堵上……", "唔……这步好凶！" }));
            HerTurnSoon();
        }

        // Over when someone has five through the last stone or the board is full: count it and let her react.
        bool Finish(int cell)
        {
            var line = cell >= 0 ? Gmk.FiveAt(game.Board, cell) : null;
            int winner = line != null ? game.Board[cell] : Gmk.Empty;
            if (winner == Gmk.Empty && cell >= 0 && !Gmk.Full(game.Board)) return false;
            game.Over = true;
            game.HerTurn = false;
            game.Line = line;
            Render();
            bond.RollDay(DateTime.Now);
            bool firstToday = bond.GomokuWins + bond.GomokuLosses + bond.GomokuDraws == 0;
            string said, clip, subject;
            if (winner == Gmk.Her)
            {
                bond.GomokuWins++; bond.GomokuWinsAll++;
                said = Pick(new[] { "耶！五子连珠～鱼鱼赢啦！", "嘿嘿，鱼鱼赢啦！主人要不要再来一局？", "鱼鱼的五子棋可是练过的！" });
                clip = "点击回应-开心跃动"; subject = "五子棋输了"; status.Text = "鱼鱼赢了！";
            }
            else if (winner == Gmk.Owner)
            {
                bond.GomokuLosses++; bond.GomokuLossesAll++;
                said = Pick(new[] { "呜……被主人连成五个了！不服，再来！", "主人好厉害……鱼鱼下次一定赢回来！", "哼！这局不算，鱼鱼刚刚走神了！" });
                clip = companionRandom.NextDouble() < .5 ? "点击回应-傲娇生气" : "玩游戏气急败坏"; subject = "五子棋赢了"; status.Text = "主人赢了！";
            }
            else
            {
                bond.GomokuDraws++; bond.GomokuDrawsAll++;
                said = "棋盘都下满啦……和棋！势均力敌～";
                clip = "东张西望"; subject = "五子棋和棋"; status.Text = "和棋！";
            }
            if (firstToday) { bond.Plays++; AddAffection(1); }
            NoteInteraction();
            SaveBondSoon();
            Score();
            end.Visibility = Visibility.Visible;
            Say(said, clip);
            PetEvent("play", subject, game.Moves, said: said, ownReaction: true);
            return true;
        }

        var again = BigBlueFish.Deployment.ModernUI.Button("再来一局", () => NewRound(), true);
        var quit = BigBlueFish.Deployment.ModernUI.Button("不玩了", () => panel?.Close());
        again.Margin = new Thickness(0, 0, 8, 0);
        quit.Margin = new Thickness(0);
        end.Children.Add(again);
        end.Children.Add(quit);
        canvas.MouseLeftButtonDown += (_, e) => { e.Handled = true; OwnerMove(CellAt(e.GetPosition(canvas))); };
        canvas.MouseMove += (_, e) =>
        {
            int cell = CellAt(e.GetPosition(canvas));
            if (cell < 0 || !game.Started || game.Over || game.HerTurn || game.Board[cell] != Gmk.Empty) { ghost.Visibility = Visibility.Collapsed; return; }
            ghost.Fill = Stone(game.OwnerBlack);
            Canvas.SetLeft(ghost, margin + cell % Gmk.Size * step - 11);
            Canvas.SetTop(ghost, margin + cell / Gmk.Size * step - 11);
            ghost.Visibility = Visibility.Visible;
        };
        canvas.MouseLeave += (_, _) => ghost.Visibility = Visibility.Collapsed;

        for (int i = 0; i < Hands.Length; i++)
        {
            int mine = i;
            var button = BigBlueFish.Deployment.ModernUI.Button(Hands[i], () => Rps(mine), i == 0);
            button.Margin = new Thickness(0, 0, 8, 0);
            button.MinWidth = 64;
            rps.Children.Add(button);
        }

        NewRound(true);
        ShowPetPanel("和鱼鱼下五子棋", body, size + 48, false);
        panel = petPanel;
        if (panel == null) { gomokuGame = null; return; }
        panel.Closed += (_, _) =>
        {
            game.Timer?.Stop();
            bool unfinished = game.Started && !game.Over && game.Moves > 0;
            if (gomokuGame == game) gomokuGame = null;
            if (unfinished && !companionClosed && !exitAnimation) Say("这盘先不下啦？好吧～棋盘鱼鱼先收着，下次再来！");
        };
    }

    // 聊天：「来下五子棋」 opens the board; questions about the game (怎么下、规则…) go to the model as usual.
    private static readonly Regex GomokuAsk = new(@"五子棋|五子连珠|连珠棋|gomoku", RegexOptions.IgnoreCase);

    private bool TryGomokuChat(string message)
    {
        if (message.Length > 40 || !GomokuAsk.IsMatch(message) || TttNotNow.IsMatch(message)) return false;
        if (Energy() < GomokuCost + 5) { ChatReply(message, "鱼鱼玩累了……歇一会儿再陪主人下好不好～", "哈欠连天", remember: false); return true; }
        ChatReply(message, Pick(new[] { "好呀！先猜拳，赢的执黑先下～", "来！鱼鱼的五子棋可厉害了～先猜拳！" }), remember: false);
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(ShowGomoku));
        return true;
    }
}
