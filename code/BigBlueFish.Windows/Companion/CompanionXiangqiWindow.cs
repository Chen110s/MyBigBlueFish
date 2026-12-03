using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Xq = BigBlueFish.Windows.CompanionXiangqi;

namespace BigBlueFish.Windows;

// 象棋 in a panel beside her, like 五子棋: rock-paper-scissors decides who plays 红 (红 moves first); the owner's side is always
// at the bottom of the board. Click a piece of yours, then one of the marked points. She thinks a moment (off the UI thread),
// says 将军, grumbles when she loses her 车 and is pleased when she takes yours; 认输 ends the game. While the board is open she
// stays where she is and keeps her chatter to herself. Opened from the play panel, the context menu, the chat (「下象棋」) or her
// invitation.
public partial class MainWindow
{
    private const int XiangqiCost = 8;

    private sealed class XiangqiGame
    {
        public int[] Board = Xq.Start();
        public bool Started, Over, HerTurn;
        public int OwnerSide = Xq.Red, Side = Xq.Red, Plies, Quiet, LastFrom = -1, LastTo = -1, Selected = -1;
        public readonly List<ulong> Seen = [];
        public readonly Dictionary<ulong, int> Counts = [];
        public DispatcherTimer? Timer;
        public int HerSide => -OwnerSide;
    }

    private XiangqiGame? xiangqiGame;

    private void ShowXiangqi()
    {
        if (xiangqiGame != null && petPanel is { IsVisible: true } open) { open.Activate(); return; }
        if (!PlayReady(XiangqiCost)) return;
        chatWindow?.Close();
        const double step = 34, margin = 24, radius = 15;
        double width = margin * 2 + step * (Xq.Files - 1), height = margin * 2 + step * (Xq.Rows - 1);
        var muted = Brushes.SlateGray;
        var body = new StackPanel();

        var score = new TextBlock { Foreground = muted, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        void Score()
        {
            bond.RollDay(DateTime.Now);
            score.Text = $"今天：鱼鱼赢 {bond.XiangqiWins} · 主人赢 {bond.XiangqiLosses} · 和棋 {bond.XiangqiDraws}";
            score.ToolTip = $"一共：鱼鱼赢 {bond.XiangqiWinsAll} · 主人赢 {bond.XiangqiLossesAll} · 和棋 {bond.XiangqiDrawsAll}";
        }
        Score();
        body.Children.Add(score);

        var levelRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        levelRow.Children.Add(new TextBlock { Text = "难度", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        var level = new ComboBox { MinWidth = 100, VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "入门：看两步，常走次一点的棋 · 认真：看三步 · 高手：想得最久（换了马上生效）" };
        System.Windows.Automation.AutomationProperties.SetName(level, "象棋难度");
        foreach (var name in Xq.Levels) level.Items.Add(name);
        level.SelectedIndex = preferences.XiangqiLevel;
        level.SelectionChanged += (_, _) => { if (level.SelectedIndex >= 0) { preferences.XiangqiLevel = level.SelectedIndex; SaveCompanion(); } };
        levelRow.Children.Add(level);
        body.Children.Add(levelRow);

        var status = new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };
        body.Children.Add(status);
        var rps = new WrapPanel();
        body.Children.Add(rps);

        var wood = new SolidColorBrush(Color.FromRgb(238, 206, 148));
        var canvas = new Canvas { Width = width, Height = height, Background = wood, Cursor = Cursors.Hand, ClipToBounds = true };
        var boardFrame = new Border { Child = canvas, CornerRadius = new CornerRadius(6), BorderBrush = new SolidColorBrush(Color.FromRgb(176, 132, 72)),
            BorderThickness = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 2) };
        System.Windows.Automation.AutomationProperties.SetName(canvas, "象棋棋盘");
        body.Children.Add(boardFrame);

        Window? panel = null;
        XiangqiGame game = null!;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
        body.Children.Add(buttons); // filled once the board is ready
        body.Children.Add(new TextBlock { Text = "红方先走，主人的棋子在下面。点自己的棋子，再点亮起来的点落子。没有棋可走就输了；同一局面出现第三次、或者双方 60 回合都没吃子，判和。",
            Foreground = muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });

        // ------------------------------------------------ the board, drawn once
        var lines = new SolidColorBrush(Color.FromRgb(120, 78, 32));
        double X(int file) => margin + file * step;
        double Y(int row) => margin + row * step;
        void Seg(double x1, double y1, double x2, double y2, double thick = 1)
            => canvas.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = lines, StrokeThickness = thick });
        for (int r = 0; r < Xq.Rows; r++) Seg(X(0), Y(r), X(8), Y(r), r is 0 or 9 ? 1.6 : 1);
        for (int f = 0; f < Xq.Files; f++)
        {
            if (f is 0 or 8) { Seg(X(f), Y(0), X(f), Y(9), 1.6); continue; }
            Seg(X(f), Y(0), X(f), Y(4));
            Seg(X(f), Y(5), X(f), Y(9));
        }
        Seg(X(3), Y(0), X(5), Y(2)); Seg(X(5), Y(0), X(3), Y(2));
        Seg(X(3), Y(7), X(5), Y(9)); Seg(X(5), Y(7), X(3), Y(9));
        // the little corner marks where the 炮 and 兵 start
        void Marks(int row, int file)
        {
            const double gap = 3, arm = 6;
            foreach (int sx in new[] { -1, 1 })
            {
                if (file + sx < 0 || file + sx > 8) continue;
                foreach (int sy in new[] { -1, 1 })
                {
                    double x = X(file) + sx * gap, y = Y(row) + sy * gap;
                    Seg(x, y, x + sx * arm, y, .8);
                    Seg(x, y, x, y + sy * arm, .8);
                }
            }
        }
        foreach (int f in new[] { 1, 7 }) { Marks(2, f); Marks(7, f); }
        foreach (int f in new[] { 0, 2, 4, 6, 8 }) { Marks(3, f); Marks(6, f); }
        var riverFont = new FontFamily("KaiTi, STKaiti, Microsoft YaHei UI");
        void River(string text, double x)
        {
            var t = new TextBlock { Text = text, FontFamily = riverFont, FontSize = 18, Foreground = lines, Opacity = .8 };
            t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(t, x - t.DesiredSize.Width / 2);
            Canvas.SetTop(t, (Y(4) + Y(5)) / 2 - t.DesiredSize.Height / 2);
            canvas.Children.Add(t);
        }
        River("楚 河", X(2));
        River("漢 界", X(6));
        var pieces = new Canvas { IsHitTestVisible = false };
        canvas.Children.Add(pieces);

        // board square ↔ where it is drawn (the owner's side always at the bottom)
        (int Row, int File) Shown(int sq) => game.OwnerSide == Xq.Red ? (Xq.Row(sq), Xq.File(sq)) : (9 - Xq.Row(sq), 8 - Xq.File(sq));
        int FromShown(int row, int file) => game.OwnerSide == Xq.Red ? Xq.Sq(row, file) : Xq.Sq(9 - row, 8 - file);

        var redInk = new SolidColorBrush(Color.FromRgb(196, 30, 36));
        var blackInk = new SolidColorBrush(Color.FromRgb(34, 34, 40));
        var face = new RadialGradientBrush(Color.FromRgb(255, 246, 222), Color.FromRgb(232, 200, 140)) { GradientOrigin = new Point(.4, .35) };
        var pieceFont = new FontFamily("KaiTi, STKaiti, Microsoft YaHei UI");
        UIElement Piece(int p, bool selected)
        {
            var ink = p > 0 ? redInk : blackInk;
            var grid = new Grid { Width = radius * 2, Height = radius * 2 };
            grid.Children.Add(new Ellipse { Fill = face, Stroke = selected ? new SolidColorBrush(Color.FromRgb(40, 120, 220)) : ink, StrokeThickness = selected ? 3 : 1.6,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 3, ShadowDepth = 1.5, Opacity = .35 } });
            grid.Children.Add(new Ellipse { Margin = new Thickness(3), Stroke = ink, StrokeThickness = .8, Opacity = .7 });
            grid.Children.Add(new TextBlock { Text = Xq.Name(p), Foreground = ink, FontFamily = pieceFont, FontSize = 18, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -2, 0, 0) });
            return grid;
        }
        void Place(UIElement e, int sq, double size)
        {
            var (row, file) = Shown(sq);
            Canvas.SetLeft(e, X(file) - size / 2);
            Canvas.SetTop(e, Y(row) - size / 2);
            pieces.Children.Add(e);
        }

        List<int> Targets() => game.Selected < 0 ? [] : Xq.Legal(game.Board, game.OwnerSide).Where(m => Xq.From(m) == game.Selected).Select(Xq.To).ToList();

        void Render()
        {
            pieces.Children.Clear();
            var lastBrush = new SolidColorBrush(Color.FromArgb(150, 40, 120, 220));
            if (game.LastFrom >= 0)
            {
                Place(new Ellipse { Width = 10, Height = 10, Stroke = lastBrush, StrokeThickness = 2 }, game.LastFrom, 10);
                Place(new Ellipse { Width = radius * 2 + 8, Height = radius * 2 + 8, Stroke = lastBrush, StrokeThickness = 2, StrokeDashArray = [2, 2] }, game.LastTo, radius * 2 + 8);
            }
            for (int sq = 0; sq < Xq.Squares; sq++)
                if (game.Board[sq] != 0) Place(Piece(game.Board[sq], sq == game.Selected), sq, radius * 2);
            foreach (int to in Targets())
            {
                bool take = game.Board[to] != 0;
                var mark = take
                    ? new Ellipse { Width = radius * 2 + 4, Height = radius * 2 + 4, Stroke = new SolidColorBrush(Color.FromRgb(46, 160, 90)), StrokeThickness = 3 }
                    : new Ellipse { Width = 11, Height = 11, Fill = new SolidColorBrush(Color.FromArgb(200, 46, 160, 90)) };
                Place(mark, to, take ? radius * 2 + 4 : 11);
            }
            canvas.Opacity = game.Started ? 1 : .6;
            canvas.Cursor = game.Started && !game.Over && !game.HerTurn ? Cursors.Hand : Cursors.Arrow;
        }

        int SquareAt(Point p)
        {
            int file = (int)Math.Round((p.X - margin) / step), row = (int)Math.Round((p.Y - margin) / step);
            if (row < 0 || row >= Xq.Rows || file < 0 || file >= Xq.Files) return -1;
            double dx = p.X - X(file), dy = p.Y - Y(row);
            return dx * dx + dy * dy <= step * step * .2 ? FromShown(row, file) : -1;
        }

        string SideName(int side) => side == Xq.Red ? "红方" : "黑方";
        var resign = BigBlueFish.Deployment.ModernUI.Button("认输", () => { });
        var again = BigBlueFish.Deployment.ModernUI.Button("再来一局", () => { }, true);
        var quit = BigBlueFish.Deployment.ModernUI.Button("不玩了", () => panel?.Close());
        again.Margin = resign.Margin = new Thickness(0, 0, 8, 0);
        quit.Margin = new Thickness(0);

        void Buttons()
        {
            resign.Visibility = game.Started && !game.Over && game.Plies >= 2 ? Visibility.Visible : Visibility.Collapsed;
            again.Visibility = game.Over ? Visibility.Visible : Visibility.Collapsed;
            quit.Visibility = game.Over ? Visibility.Visible : Visibility.Collapsed;
        }

        void NewRound(bool first = false)
        {
            if (!first && !PlayReady(XiangqiCost)) { status.Text = "鱼鱼累了，先休息一下吧～"; return; }
            game?.Timer?.Stop();
            game = xiangqiGame = new XiangqiGame();
            status.Text = "先猜拳，赢的执红先走！";
            rps.Visibility = Visibility.Visible;
            Buttons();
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
            game.OwnerSide = herFirst ? Xq.Black : Xq.Red;
            Remember();
            rps.Visibility = Visibility.Collapsed;
            SpendPlay(XiangqiCost, counted: false);
            PlayClip("下五子棋", "Xiangqi"); // she sits down at the board
            Say($"你出{Hands[mine]}，鱼鱼出{Hands[hers]}——" + (herFirst ? "鱼鱼执红先走！" : "主人执红先走～"));
            Buttons();
            if (herFirst) HerTurnSoon();
            else { status.Text = "轮到主人（红方）"; Render(); }
        }

        // the position now, for repetitions (and for her search: going back to one of these is a draw)
        int Remember()
        {
            ulong hash = Xq.Hash(game.Board, game.Side);
            game.Seen.Add(hash);
            return game.Counts[hash] = game.Counts.GetValueOrDefault(hash) + 1;
        }

        // Plays `move` for the side to move; true when the game is over.
        bool Play(int move)
        {
            int from = Xq.From(move), to = Xq.To(move);
            int taken = game.Board[to];
            game.Board[to] = game.Board[from];
            game.Board[from] = 0;
            game.LastFrom = from; game.LastTo = to;
            game.Selected = -1;
            game.Plies++;
            game.Quiet = taken != 0 ? 0 : game.Quiet + 1;
            game.Side = -game.Side;
            int repeats = Remember();
            Buttons();
            if (Xq.Legal(game.Board, game.Side).Count == 0)
            {
                Finish(-game.Side, Xq.InCheck(game.Board, game.Side) ? "将死" : "困毙");
                return true;
            }
            if (repeats >= 3) { Finish(0, "同一局面出现了三次"); return true; }
            if (game.Quiet >= Xq.NoCaptureDraw) { Finish(0, "双方 60 回合都没有吃子"); return true; }
            return false;
        }

        void HerTurnSoon()
        {
            game.HerTurn = true;
            Render();
            status.Text = "鱼鱼在想……";
            var current = game;
            var timer = game.Timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350 + companionRandom.Next(500)) };
            timer.Tick += async (_, _) =>
            {
                timer.Stop();
                if (current != game || xiangqiGame != current || current.Over) return;
                var copy = (int[])current.Board.Clone();
                var seen = current.Seen.ToArray();
                int lvl = preferences.XiangqiLevel, seed = companionRandom.Next(), side = current.HerSide;
                int move = await Task.Run(() => Xq.Choose(copy, side, lvl, new Random(seed), seen));
                if (current == game && xiangqiGame == current && !current.Over) HerMove(move);
            };
            timer.Start();
        }

        void HerMove(int move)
        {
            game.HerTurn = false;
            if (move < 0 || !Xq.IsLegal(game.Board, game.HerSide, move)) { Finish(game.OwnerSide, "鱼鱼没有棋可走了"); return; }
            int taken = game.Board[Xq.To(move)];
            if (Play(move)) return;
            status.Text = Xq.InCheck(game.Board, game.OwnerSide) ? $"将军！轮到主人（{SideName(game.OwnerSide)}）" : $"轮到主人（{SideName(game.OwnerSide)}）";
            Render();
            string? remark = null;
            if (Xq.InCheck(game.Board, game.OwnerSide)) remark = Pick(new[] { "将军！", "将！主人小心老帅～", "嘿嘿，将军～" });
            else if (Xq.Kind(taken) == Xq.Rook) remark = Pick(new[] { "主人的车，鱼鱼收下啦～", "吃车！嘿嘿，这下主人难受了吧～" });
            else if (Xq.Kind(taken) is Xq.Horse or Xq.Cannon) remark = Pick(new[] { $"这个{Xq.Name(taken)}鱼鱼就不客气啦～", "吃掉！鱼鱼可是在认真下的～" });
            if (remark != null && companionRandom.NextDouble() < .75) Say(remark);
        }

        void OwnerClick(int sq)
        {
            if (sq < 0 || !game.Started || game.Over || game.HerTurn) return;
            int p = game.Board[sq];
            if (p != 0 && Xq.Side(p) == game.OwnerSide)
            {
                game.Selected = game.Selected == sq ? -1 : sq;
                Render();
                return;
            }
            if (game.Selected < 0) return;
            int move = Xq.Move(game.Selected, sq);
            if (!Xq.IsLegal(game.Board, game.OwnerSide, move))
            {
                // a move into check, or not how the piece moves
                var board = (int[])game.Board.Clone();
                var pseudo = new List<int>();
                Xq.Pseudo(board, game.OwnerSide, pseudo);
                if (pseudo.Contains(move)) status.Text = Xq.InCheck(board, game.OwnerSide) ? "正被将军呢，这步解不了将～" : "这步走了会被将军（或者老将对脸），换一步吧～";
                return;
            }
            int taken = game.Board[sq];
            NoteInteraction();
            if (Play(move)) return;
            if (Xq.InCheck(game.Board, game.HerSide) && companionRandom.NextDouble() < .7) Say(Pick(new[] { "哎呀，被将军了……", "唔……鱼鱼得想想怎么解将……" }));
            else if (Xq.Kind(taken) == Xq.Rook && companionRandom.NextDouble() < .8) Say(Pick(new[] { "啊！鱼鱼的车……", "呜，车没了……主人好狠！" }));
            else if (Xq.Kind(taken) is Xq.Horse or Xq.Cannon && companionRandom.NextDouble() < .5) Say(Pick(new[] { "被吃掉了……没关系，鱼鱼还有后手！", "哼，这个让给主人啦～" }));
            HerTurnSoon();
        }

        // winner: a side, or 0 for a draw
        void Finish(int winner, string how)
        {
            game.Over = true;
            game.HerTurn = false;
            game.Selected = -1;
            game.Timer?.Stop();
            Buttons();
            Render();
            bond.RollDay(DateTime.Now);
            bool firstToday = bond.XiangqiWins + bond.XiangqiLosses + bond.XiangqiDraws == 0;
            string said, clip, subject;
            if (winner == game.HerSide)
            {
                bond.XiangqiWins++; bond.XiangqiWinsAll++;
                said = how switch
                {
                    "将死" => Pick(new[] { "将死！鱼鱼赢啦～", "嘿嘿，将军——没地方跑了吧！鱼鱼赢啦！" }),
                    "认输" => Pick(new[] { "主人认输啦？那鱼鱼就不客气地收下这一局～", "嘿嘿，鱼鱼赢啦！下次再接再厉哦～" }),
                    _ => Pick(new[] { "主人没有棋可走啦……鱼鱼赢了！", "困毙！鱼鱼赢啦～" })
                };
                clip = "点击回应-开心跃动"; subject = "象棋输了"; status.Text = how == "认输" ? "主人认输，鱼鱼赢了！" : $"{how}，鱼鱼赢了！";
            }
            else if (winner == game.OwnerSide)
            {
                bond.XiangqiLosses++; bond.XiangqiLossesAll++;
                said = Pick(new[] { "呜……被将死了！不服，再来一局！", "主人好厉害……鱼鱼的老将没地方跑了……", "哼！这局不算，鱼鱼刚刚走神了！" });
                clip = companionRandom.NextDouble() < .5 ? "点击回应-傲娇生气" : "玩游戏气急败坏"; subject = "象棋赢了"; status.Text = $"{how}，主人赢了！";
            }
            else
            {
                bond.XiangqiDraws++; bond.XiangqiDrawsAll++;
                said = Pick(new[] { "和棋！势均力敌～", "下不动啦……握手言和～" });
                clip = "东张西望"; subject = "象棋和棋"; status.Text = $"{how}，和棋！";
            }
            if (firstToday) { bond.Plays++; AddAffection(1); }
            NoteInteraction();
            SaveBondSoon();
            Score();
            Say(said, clip);
            PetEvent("play", subject, game.Plies, said: said, ownReaction: true);
        }

        resign.Click += (_, _) =>
        {
            if (!game.Started || game.Over) return;
            Finish(game.HerSide, "认输");
        };
        again.Click += (_, _) => NewRound();
        buttons.Children.Add(resign);
        buttons.Children.Add(again);
        buttons.Children.Add(quit);
        canvas.MouseLeftButtonDown += (_, e) => { e.Handled = true; OwnerClick(SquareAt(e.GetPosition(canvas))); };

        for (int i = 0; i < Hands.Length; i++)
        {
            int mine = i;
            var button = BigBlueFish.Deployment.ModernUI.Button(Hands[i], () => Rps(mine), i == 0);
            button.Margin = new Thickness(0, 0, 8, 0);
            button.MinWidth = 64;
            rps.Children.Add(button);
        }

        NewRound(true);
        ShowPetPanel("和鱼鱼下象棋", body, width + 52, false);
        panel = petPanel;
        if (panel == null) { xiangqiGame = null; return; }
        panel.Closed += (_, _) =>
        {
            game.Timer?.Stop();
            bool unfinished = game.Started && !game.Over && game.Plies > 0;
            if (xiangqiGame == game) xiangqiGame = null;
            if (unfinished && !companionClosed && !exitAnimation) Say("这盘先不下啦？好吧～棋子鱼鱼先摆着，下次接着来！");
        };
    }

    // 聊天：「来下象棋」 opens the board; questions about the game (怎么下、规则…) go to the model as usual.
    private static readonly Regex XiangqiAsk = new(@"(中国)?象棋|xiangqi", RegexOptions.IgnoreCase);

    private bool TryXiangqiChat(string message)
    {
        if (message.Length > 40 || !XiangqiAsk.IsMatch(message) || message.Contains("国际象棋") || TttNotNow.IsMatch(message)) return false;
        if (Energy() < XiangqiCost + 5) { ChatReply(message, "鱼鱼玩累了……歇一会儿再陪主人下好不好～", "哈欠连天", remember: false); return true; }
        ChatReply(message, Pick(new[] { "好呀！先猜拳，赢的执红先走～", "来！鱼鱼的象棋可是练过的～先猜拳！" }), remember: false);
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(ShowXiangqi));
        return true;
    }
}
