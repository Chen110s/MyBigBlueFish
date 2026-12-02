using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace BigBlueFish.Windows;

// Growing up. A new pet (no bond.json yet) starts as an egg: it only takes food, and once it is fed full (饱腹 100) it hatches
// at the smallest size (缩放 50 %); then she grows 1 % a minute while she is running, up to 100 %. Moving the size slider
// while she grows keeps the size the owner chose. 设置 →「互动与关怀」can start over from an egg.
internal static class CompanionGrowth
{
    internal const string Egg = "Egg", Young = "Young", Grown = "Grown";
    internal const double HatchPercent = 50, StepPerMinute = 1;

    internal static double ScaleFor(double percent) => Math.Round(Math.Clamp(percent, HatchPercent, 100) / 100, 2);

    // How cracked the shell looks: none, a little, a lot.
    internal static int Cracks(double fullness) => fullness >= 75 ? 2 : fullness >= 40 ? 1 : 0;

    // Whole minutes of growth from the seconds she has been running; the rest carries over.
    internal static (int Whole, double Left) Minutes(double seconds) => ((int)Math.Floor(seconds / 60), seconds - Math.Floor(seconds / 60) * 60);

    // The line for a size she has just grown past (60 %, 70 %, 80 %, 90 %), or null.
    internal static string? Milestone(double before, double after)
    {
        foreach (int mark in new[] { 90, 80, 70, 60 })
            if (before < mark && after >= mark)
                return mark switch
                {
                    60 => "鱼鱼好像长高了一点点！",
                    70 => "嘿嘿，鱼鱼又长大啦～",
                    80 => "快看快看，鱼鱼已经长这么大了！",
                    _ => "再长一点点，鱼鱼就是大鱼鱼啦！"
                };
        return null;
    }
}

// The egg, drawn: pale blue with darker spots, rocking about its bottom, cracking as it gets full, and the hatch (the top of the
// shell flies off in a flash, the bottom half stays a moment around her).
internal sealed class CompanionEggView : FrameworkElement
{
    public double CenterX, Bottom, EggHeight;
    public double Angle;          // degrees, about the bottom point
    public double Squash = 1;     // < 1 flattens (a bounce when fed)
    public int Cracks;
    public double Hatch = -1;     // -1: not hatching; 0–1: progress
    public double Time;
    private readonly List<(double X, double Y, double Phase)> sparkles = new();

    private static readonly Brush Shadow = Frozen(new SolidColorBrush(Color.FromArgb(38, 30, 40, 70)));
    private static readonly Brush Spot = Frozen(new SolidColorBrush(Color.FromArgb(170, 120, 160, 225)));
    private static readonly Brush Shine = Frozen(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)));
    private static readonly Pen Rim = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(140, 168, 212)), 1.4));
    private static readonly Pen Crack = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(84, 108, 152)), 1.6) { LineJoin = PenLineJoin.Round });
    private static readonly Brush Shell = Frozen(new RadialGradientBrush(Color.FromRgb(252, 254, 255), Color.FromRgb(196, 222, 248))
    { GradientOrigin = new Point(.35, .3), Center = new Point(.42, .38), RadiusX = .75, RadiusY = .75 });

    private static T Frozen<T>(T value) where T : Freezable { value.Freeze(); return value; }

    public CompanionEggView()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        Focusable = false;
        var random = new Random(7);
        for (int i = 0; i < 9; i++) sparkles.Add((random.NextDouble() * 2 - 1, -random.NextDouble() * 1.2, random.NextDouble()));
    }

    // The egg outline with its bottom centre at (x, y): narrower at the top.
    private static Geometry EggShape(double x, double y, double w, double h)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x, y - h), true, true);
            c.BezierTo(new Point(x + w * .36, y - h), new Point(x + w * .5, y - h * .62), new Point(x + w * .5, y - h * .38), true, true);
            c.BezierTo(new Point(x + w * .5, y - h * .12), new Point(x + w * .28, y), new Point(x, y), true, true);
            c.BezierTo(new Point(x - w * .28, y), new Point(x - w * .5, y - h * .12), new Point(x - w * .5, y - h * .38), true, true);
            c.BezierTo(new Point(x - w * .5, y - h * .62), new Point(x - w * .36, y - h), new Point(x, y - h), true, true);
        }
        g.Freeze();
        return g;
    }

    // The zigzag the shell breaks along, across the middle (fraction 0–1 of it drawn, from the right).
    private static List<Point> Zigzag(double x, double y, double w, double h, double fraction)
    {
        var points = new List<Point>();
        const int teeth = 8;
        int shown = Math.Max(1, (int)Math.Ceiling(teeth * Math.Clamp(fraction, 0, 1)));
        for (int i = 0; i <= shown; i++)
        {
            double u = 1 - i / (double)teeth; // from the right edge leftwards
            points.Add(new Point(x - w * .55 + w * 1.1 * u, y - h * .52 + (i % 2 == 0 ? -1 : 1) * h * .05));
        }
        return points;
    }

    private static Geometry Polyline(IReadOnlyList<Point> points, bool closed)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(points[0], closed, closed);
            for (int i = 1; i < points.Count; i++) c.LineTo(points[i], true, true);
        }
        g.Freeze();
        return g;
    }

    private void DrawShell(DrawingContext dc, Geometry shape, double x, double y, double w, double h)
    {
        dc.DrawGeometry(Shell, null, shape);
        dc.PushClip(shape);
        foreach (var (sx, sy, r) in new[] { (-.18, -.30, .07), (.15, -.56, .05), (.22, -.24, .045), (-.05, -.78, .04), (-.27, -.58, .035), (.02, -.14, .03) })
            dc.DrawEllipse(Spot, null, new Point(x + w * sx, y + h * sy), w * r, w * r * .9);
        dc.DrawEllipse(Shine, null, new Point(x - w * .17, y - h * .72), w * .07, h * .11);
        dc.Pop();
        dc.DrawGeometry(null, Rim, shape);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (EggHeight <= 0) return;
        double h = EggHeight, w = h * .78, x = CenterX, y = Bottom;
        double hatch = Hatch;
        double fade = hatch < .75 ? 1 : Math.Clamp(1 - (hatch - .75) / .25, 0, 1);
        dc.DrawEllipse(Shadow, null, new Point(x, y - 1), w * .46 * (hatch < 0 ? 1 : .6 + .4 * fade), h * .055);
        dc.PushTransform(new RotateTransform(Angle, x, y));
        dc.PushTransform(new ScaleTransform(1 / Math.Sqrt(Squash), Squash, x, y));
        var shape = EggShape(x, y, w, h);
        if (hatch < 0)
        {
            DrawShell(dc, shape, x, y, w, h);
            if (Cracks >= 1)
            {
                dc.PushClip(shape);
                dc.DrawGeometry(null, Crack, Polyline(Zigzag(x, y, w, h, Cracks >= 2 ? .7 : .3), false));
                dc.Pop();
            }
        }
        else
        {
            var zig = Zigzag(x, y, w, h, 1);
            double split = Math.Clamp(hatch / .35, 0, 1);       // the crack runs round
            double fly = Math.Clamp((hatch - .35) / .4, 0, 1);  // the top flies off
            var below = new List<Point>(zig) { new(x - w, y + h), new(x + w, y + h) };
            var above = new List<Point>(zig) { new(x - w, y - h * 2), new(x + w, y - h * 2) };
            // bottom half
            dc.PushOpacity(fade);
            dc.PushClip(Polyline(below, true));
            DrawShell(dc, shape, x, y, w, h);
            dc.Pop();
            dc.Pop();
            // top half
            if (fly < 1)
            {
                double e = 1 - Math.Pow(1 - fly, 2);
                dc.PushOpacity(1 - fly);
                dc.PushTransform(new TranslateTransform(w * .25 * e, -h * .7 * e));
                dc.PushTransform(new RotateTransform(28 * e, x, y - h * .5));
                dc.PushClip(Polyline(above, true));
                DrawShell(dc, shape, x, y, w, h);
                dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
            }
            if (fly <= 0)
            {
                dc.PushClip(shape);
                dc.DrawGeometry(null, Crack, Polyline(Zigzag(x, y, w, h, Math.Max(.7, split)), false));
                dc.Pop();
            }
            // flash
            if (hatch is > .3 and < .8)
            {
                double f = (hatch - .3) / .5;
                var glow = new RadialGradientBrush(Color.FromArgb((byte)(200 * (1 - f)), 255, 252, 230), Color.FromArgb(0, 255, 252, 230));
                dc.DrawEllipse(glow, null, new Point(x, y - h * .55), w * (.4 + 1.4 * f), w * (.4 + 1.4 * f));
            }
        }
        dc.Pop();
        dc.Pop();
        // sparkles around the hatch
        if (hatch is > .35 and < 1)
        {
            foreach (var (sx, sy, phase) in sparkles)
            {
                double t = (hatch - .35) / .65;
                double a = Math.Sin(Math.PI * Math.Clamp(t * 1.3 - phase * .3, 0, 1));
                if (a <= 0) continue;
                var center = new Point(x + sx * w * .9, y - h * .5 + sy * h * .7 - t * h * .3);
                double r = 4 + 3 * a;
                var star = new Point[] { new(center.X, center.Y - r), new(center.X + r * .25, center.Y - r * .25), new(center.X + r, center.Y),
                    new(center.X + r * .25, center.Y + r * .25), new(center.X, center.Y + r), new(center.X - r * .25, center.Y + r * .25),
                    new(center.X - r, center.Y), new(center.X - r * .25, center.Y - r * .25) };
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(230 * a), 255, 214, 110)), null, Polyline(star, true));
            }
        }
    }
}

public partial class MainWindow
{
    private CompanionEggView? eggView;
    private DispatcherTimer? eggTimer;
    private readonly Stopwatch eggClock = Stopwatch.StartNew();
    private double eggKickAt = -10, eggKickAmplitude, eggKickTau = .5, eggKickFrequency = 1.6, eggBounceAt = -10, nextEggRock, eggHatchStart = -1;
    private bool eggFishShown, eggSpeaking;
    private double growthSeconds;
    private int growthPending;
    private DateTime nextEggHint = DateTime.MinValue;

    private bool EggActive => bond.Stage == CompanionGrowth.Egg;
    private bool Growing => bond.Stage == CompanionGrowth.Young;

    // The element that holds her clip (the sprite host around videoImage).
    private UIElement? SpriteHostElement()
    {
        if (videoImage == null) return null;
        FrameworkElement element = videoImage;
        while (element.Parent is FrameworkElement parent && parent != companionLayout) element = parent;
        return element;
    }

    // At the start (an egg is in bond.json) or when starting over: her clips are hidden and paused, the egg takes her place.
    private void ShowEgg()
    {
        if (eggView != null || videoImage == null) return;
        if (Math.Abs(preferences.Scale - CompanionGrowth.ScaleFor(CompanionGrowth.HatchPercent)) > .001) ApplyGrowthScale(CompanionGrowth.ScaleFor(CompanionGrowth.HatchPercent));
        var view = new CompanionEggView { IsHitTestVisible = true };
        eggView = view;
        eggHatchStart = -1;
        eggFishShown = false;
        if (SpriteHostElement() is { } host) host.Visibility = Visibility.Hidden;
        companionLayout.Children.Insert(Math.Min(1, companionLayout.Children.Count), view);
        eggTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        eggTimer.Tick += (_, _) => EggFrame();
        eggTimer.Start();
        nextEggRock = eggClock.Elapsed.TotalSeconds + 2;
        EggFrame();
        UpdateCompanionVisibility(); // pauses her clips
    }

    private void RemoveEgg()
    {
        eggTimer?.Stop();
        eggTimer = null;
        if (eggView != null) companionLayout.Children.Remove(eggView);
        eggView = null;
        if (SpriteHostElement() is { } host) host.Visibility = Visibility.Visible;
        UpdateCompanionVisibility();
    }

    private void KickEgg(double degrees, double tau = .5, double frequency = 1.6)
    {
        eggKickAt = eggClock.Elapsed.TotalSeconds;
        eggKickAmplitude = degrees * (companionRandom.NextDouble() < .5 ? 1 : -1);
        eggKickTau = tau;
        eggKickFrequency = frequency;
    }

    private void EggFrame()
    {
        if (eggView is not { } view) return;
        double now = eggClock.Elapsed.TotalSeconds;
        var body = UprightVisibleBounds;
        view.CenterX = body.X + body.Width / 2;
        view.Bottom = body.Bottom - SpriteSize * .01;
        view.EggHeight = body.Height * .62;
        view.Cracks = CompanionGrowth.Cracks(bond.Fullness);
        view.Time = now;
        if (eggHatchStart < 0)
        {
            // a little rock now and then; bigger when poked or fed
            if (now >= nextEggRock)
            {
                if (eggClock.Elapsed.TotalSeconds - eggKickAt > 2) KickEgg(2.5 + companionRandom.NextDouble() * 2.5);
                nextEggRock = now + 3 + companionRandom.NextDouble() * 4 - (view.Cracks * .8);
            }
            double t = now - eggKickAt;
            view.Angle = t < 4 ? eggKickAmplitude * Math.Exp(-t / eggKickTau) * Math.Sin(2 * Math.PI * eggKickFrequency * t) : 0;
            double b = now - eggBounceAt;
            view.Squash = b < 1.2 ? 1 - .09 * Math.Exp(-b / .22) * Math.Cos(2 * Math.PI * 3 * b) : 1;
            view.Hatch = -1;
        }
        else
        {
            const double duration = 2.6;
            double p = Math.Clamp((now - eggHatchStart) / duration, 0, 1);
            view.Hatch = p;
            view.Angle = p < .35 ? 9 * Math.Sin(2 * Math.PI * 5 * (now - eggHatchStart)) * (p / .35) : 0;
            view.Squash = 1;
            if (p >= .42 && !eggFishShown) { eggFishShown = true; Hatched(); }
            if (p >= 1) { RemoveEgg(); return; }
        }
        view.InvalidateVisual();
    }

    // Lines from the egg (it cannot talk: what you see and hear) get through the egg's quiet.
    private void SayEgg(string text)
    {
        eggSpeaking = true;
        try { Say(text); }
        finally { eggSpeaking = false; }
    }

    private string EggProgress => $"（饱腹 {bond.Fullness:0}/100，喂饱就会孵出来）";

    // A click on the egg (or a double click for a chat): it rocks.
    private void EggPoked(bool chat = false)
    {
        if (eggHatchStart >= 0) return;
        KickEgg(9, .6, 2.2);
        NoteInteraction();
        if (chat) { SayEgg("（蛋里的小鱼还不会说话……先喂饱她吧：右键「喂食…」，或者把食物拖到蛋上）" + EggProgress); return; }
        SayEgg(Pick(new[] { "（蛋轻轻晃了晃……里面好像有什么在动）", "（咚、咚……蛋壳里传来小小的心跳声）", "（蛋晃了一下，像是在说「我饿了」）",
            "（摸摸蛋壳，暖暖的）" }) + EggProgress);
    }

    // Fed while an egg: no refusing, no tastes; full means hatching.
    private void FeedEgg(Food food)
    {
        if (eggHatchStart >= 0) return;
        bond.RollDay(DateTime.Now);
        bond.FoodToday.TryGetValue(food.Name, out int times);
        bond.FoodToday[food.Name] = times + 1;
        bond.Feeds++;
        bond.LastFedUtc = DateTime.UtcNow;
        bond.Fullness = Math.Min(100, bond.Fullness + food.Fill);
        bond.FullnessUtc = DateTime.UtcNow;
        NoteInteraction();
        AddAffection(1);
        eggBounceAt = eggClock.Elapsed.TotalSeconds;
        KickEgg(6, .5, 2);
        SaveBondSoon();
        PetEvent("feed", food.Name, ownReaction: true);
        if (bond.Fullness >= 100) { Hatch(); return; }
        int cracks = CompanionGrowth.Cracks(bond.Fullness);
        string line = cracks == 2 ? $"（{food.Name}被蛋壳吸了进去……咔！蛋壳上的裂缝变长了）"
            : cracks == 1 ? $"（喂了{food.Name}。咔嚓——蛋壳上裂开了一道小缝！）"
            : Pick(new[] { $"（喂了{food.Name}，蛋里传来「咕嘟咕嘟」的声音）", $"（{food.Name}被一点点吃掉了，蛋暖和起来了）" });
        SayEgg(line + EggProgress);
    }

    private void Hatch()
    {
        if (eggView == null) { Hatched(); return; }
        if (eggHatchStart >= 0) return;
        SayEgg("（咔嚓、咔嚓……蛋要裂开啦！）");
        eggHatchStart = eggClock.Elapsed.TotalSeconds;
    }

    // Halfway through the hatch: she is there, at the smallest size, and starts to grow.
    private void Hatched()
    {
        double smallest = CompanionGrowth.ScaleFor(CompanionGrowth.HatchPercent);
        if (Math.Abs(preferences.Scale - smallest) > .001) ApplyGrowthScale(smallest); // hatched at the smallest size, whatever the slider said
        bond.Stage = CompanionGrowth.Young;
        bond.Growth = CompanionGrowth.HatchPercent;
        bond.HatchedUtc = DateTime.UtcNow;
        bond.GrowthScale = preferences.Scale;
        growthSeconds = 0;
        growthPending = 0;
        SaveBondNow();
        if (SpriteHostElement() is { } host) host.Visibility = Visibility.Visible;
        UpdateCompanionVisibility(); // her clips play again
        AddAffection(3);
        nextSpeech = DateTime.UtcNow.AddMinutes(2);
        Say($"{bond.Address}！鱼鱼出生啦～以后请多多关照！鱼鱼会慢慢长大的哦～", "女仆屈膝礼仪");
    }

    // CareTick while an egg: now and then a hint for a new owner who does not know what to do yet.
    private void EggTick(DateTime now)
    {
        if (eggHatchStart >= 0 || now < nextEggHint || bubble.Visibility == Visibility.Visible || !IsVisible || hiddenByUser) return;
        nextEggHint = now.AddMinutes(10);
        if (bond.Fullness < 100) SayEgg("（一颗蓝色的蛋，好像在等你喂它吃点东西。右键「喂食…」，或者把食物拖到蛋上）" + EggProgress);
    }

    // CareTick: 1 % a minute while she runs. A size step waits while she is carried, crawling, flying or tucked away.
    private void GrowthTick(double dt)
    {
        if (!Growing) return;
        var (minutes, left) = CompanionGrowth.Minutes(growthSeconds + dt);
        growthSeconds = left;
        growthPending += minutes;
        if (growthPending == 0 || dragging || crawl != null || coast != null || targetMove != null || edgeHide != null || exitAnimation) return;
        if (bond.GrowthScale > 0 && Math.Abs(preferences.Scale - bond.GrowthScale) > .005)
        {
            // the owner moved the size slider: that is her size now
            bond.Stage = CompanionGrowth.Grown;
            bond.Growth = 100;
            growthPending = 0;
            SaveBondSoon();
            if (CanChatter) Say("鱼鱼就长到主人选的这么大啦～");
            return;
        }
        double before = bond.Growth;
        bond.Growth = Math.Min(100, bond.Growth + growthPending * CompanionGrowth.StepPerMinute);
        growthPending = 0;
        ApplyGrowthScale(CompanionGrowth.ScaleFor(bond.Growth));
        if (bond.Growth >= 100)
        {
            bond.Stage = CompanionGrowth.Grown;
            AddAffection(2);
            Say($"{bond.Address}，鱼鱼长大啦！谢谢你一直陪着我～", "点击回应-开心跃动");
        }
        else if (CompanionGrowth.Milestone(before, bond.Growth) is { } line && CanChatter) Say(line);
        SaveBondSoon();
    }

    // A new size that keeps her feet where they were.
    private void ApplyGrowthScale(double scale)
    {
        double bottom = Top + Height, center = Left + Width / 2;
        preferences.Scale = scale;
        bond.GrowthScale = scale;
        ApplyCompanionScale(false);
        Left = center - Width / 2;
        Top = bottom - Height;
        ClampCompanion();
        anchor = new Point(Left, Top);
        SaveCompanion();
    }

    // Out of everything that moves her about or covers her before she turns back into an egg.
    private void LeaveEggBusyStates()
    {
        petPanel?.Close();
        chatWindow?.Close();
        LeaveKeyMouse(false);
        if (coast != null) EndCoast(false);
        LeaveEdgeHide();
        if (Crawling) StopCrawlNow(false);
        StopTargetRun();
        EndTargetSelection();
        CancelMovement();
    }

    // 设置 →「重新从蛋开始」.
    private void RestartAsEgg()
    {
        if (EggActive || companionClosed || exitAnimation) return;
        LeaveEggBusyStates();
        bond.Stage = CompanionGrowth.Egg;
        bond.Fullness = 0;
        bond.FullnessUtc = DateTime.UtcNow;
        bond.Growth = CompanionGrowth.HatchPercent;
        bond.HatchedUtc = null;
        growthSeconds = 0;
        growthPending = 0;
        ApplyGrowthScale(CompanionGrowth.ScaleFor(CompanionGrowth.HatchPercent));
        SaveBondNow();
        ShowEgg();
        nextEggHint = DateTime.UtcNow.AddMinutes(10);
        SayEgg("（鱼鱼变回了一颗蛋……喂饱她，她会再孵出来一次）" + EggProgress);
    }

    private string GrowthText() => bond.Stage switch
    {
        CompanionGrowth.Egg => $"现在还是一颗蛋：饱腹 {bond.Fullness:0}/100，喂饱就会孵出来。",
        CompanionGrowth.Young => $"鱼鱼正在长大：现在 {bond.Growth:0}%（她开着的时候每 1 分钟长 1%，长到 100% 就长大啦）。"
            + "在「陪伴与外观」里拖动缩放，她就停在你选的大小。",
        _ => "鱼鱼已经长大啦。"
    };
}
