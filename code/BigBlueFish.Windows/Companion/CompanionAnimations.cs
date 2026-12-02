using System;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BigBlueFish.Windows;
public partial class MainWindow
{
    private CompanionAnimationPolicy animationPolicy = null!;
    private CompanionVideoPlayer? videoPlayer;
    private Image? videoImage;
    private string animationPhase = "Startup";
    private CompanionAnimationRule? movementRule;
    private Point movementOrigin;
    private double movementEnd, movementStart;
    private bool movementMirrored;
    private bool exitAnimation, exitReady;
    private bool greetingNoticeActive;
    private static string WelcomeText(DateTime now)
    {
        string period = now.Hour switch { >= 5 and < 11 => "早上", >= 11 and < 14 => "中午", >= 14 and < 18 => "下午", _ => "晚上" };
        return $"主人{period}好，鱼鱼给主人请安啦~";
    }
    private const string FarewellText = "主人再见~鱼鱼喜欢主人哦";
    private void ShowGreetingNotice(string text)
    {
        ShowCompanionNotice(text);
        greetingNoticeActive = true;
        bubbleUntil = DateTime.MaxValue;
    }
    private void EndGreetingNotice()
    {
        if (!greetingNoticeActive) return;
        greetingNoticeActive = false;
        if (!bubbleIsModelReply) { speech.Cancel(); bubble.Visibility = Visibility.Collapsed; }
    }
    private static string AnimationDirectory => Path.Combine(AppContext.BaseDirectory, "assets", "fish");
    // CompanionVisibleBounds lives in CompanionCrawl.cs so it can follow the crawl rotation.

    private void StartVideoAnimations()
    {
        originalAnimationPolicy = animationPolicy = BuildBasePolicy(CompanionAnimationPolicy.Load(AnimationDirectory).Rules); // + extra clips, 动作库 pools
        ApplySkin(preferences.Skin, false); // the chosen appearance pack, if it is still there
        videoImage = new CompanionSpriteImage { Width = SpriteSize * 640 / 360, Height = SpriteSize,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Stretch = Stretch.Fill };
        companionLayout.Children.Insert(0, CreateSpriteHost(videoImage)); // hover / lean / squash effects
        videoPlayer = new(videoImage);
        videoPlayer.Failed += AnimationFailed; // self-check, retry, and stop only when it keeps failing
        videoPlayer.Warning += AnimationWarning;
        videoPlayer.FramePresented += AnimationPlayed;
        videoPlayer.FramePresented += MoveWithAnimation;
        videoPlayer.FramePresented += TargetRunFrame;
        videoPlayer.FramePresented += CrawlFrame;
        companionReady = true;
        string? welcome = null;
        if (PuppetActive) PlayAnimation(animationPolicy.Find("待机呼吸休闲"), "PuppetIdle");
        else if (EggActive) { PlayIdle(); ShowEgg(); } // a new pet: an egg until it is fed full
        else { welcome = WelcomeText(DateTime.Now); PlayAnimation(animationPolicy.Find("女仆屈膝礼仪"), "Startup"); ShowGreetingNotice(welcome); }
        File.WriteAllText("ready.status", "ready");
        PetEvent("startup", said: welcome, ownReaction: welcome != null);
    }
    private CompanionAnimationContext AnimationContext() => new(DateTime.Now,
        WorkRecognitionEnabled: false, BreakfastHour: preferences.BreakfastHour,
        LunchHour: preferences.LunchHour, DinnerHour: preferences.DinnerHour);
    private void PlayAnimation(CompanionAnimationRule rule, string phase, bool mirror = false,
        double startSeconds = 0, double? endSeconds = null)
    {
        if (!companionReady || companionClosed) return;
        if (phase is not ("Startup" or "Exit")) EndGreetingNotice();
        currentAction = rule.Id; animationPhase = phase;
        NoteAnimationStarted();
        bool suspendedDrag = phase == "Drag";
        // Clips from an appearance pack play whole unless the pack keeps the original timing (then segments apply).
        bool foreign = IsForeignClip(rule);
        videoPlayer!.Play(Path.Combine(AnimationDirectory, rule.File), mirror, AnimationFinished,
            startSeconds: foreign ? 0 : suspendedDrag ? 1.5 : startSeconds, endSeconds: foreign ? null : suspendedDrag ? 6 : endSeconds,
            playbackRate: rule.Pool == "Greeting" ? 1.5 : 1, normalize: IsSkinClip(rule));
    }
    private void PlayIdle()
    {
        if (PuppetActive) PlayAnimation(animationPolicy.Find("待机呼吸休闲"), "PuppetIdle");
        else PlayAnimation(animationPolicy.Choose("Idle", AnimationContext(), companionRandom), "Idle");
    }
    private void AnimationFinished()
    {
        if (companionClosed) return;
        if (exitAnimation) { exitReady = true; base.Close(); return; }
        if (!dragging && !hiddenByUser && !fullscreenHidden && PlayQueuedMcpAction()) return;
        if (PuppetActive) { PlayAnimation(animationPolicy.Find("待机呼吸休闲"), "PuppetIdle"); return; }
        if (animationPhase == "Drag") return; // Hold the final suspended pose until mouse release.
        if (CrawlAnimationFinished()) return;
        if (MimicAnimationFinished()) return;
        if (BehaviourAnimationFinished()) return; // fling, run to a point, chat states, trigger rules
        if (animationPhase == "Outbound" && movementRule != null)
        {
            Left = movementEnd;
            PlayAnimation(animationPolicy.Choose("Idle", AnimationContext(), companionRandom), "BetweenMoves");
            return;
        }
        if (animationPhase == "BetweenMoves" && movementRule != null)
        {
            movementStart = Left; movementEnd = movementOrigin.X;
            PlayAnimation(movementRule, "Return", !movementMirrored);
            return;
        }
        if (animationPhase == "Return") { Left = movementOrigin.X; movementRule = null; anchor = new(Left, Top); }
        if (animationPhase == "Startup")
        {
            EndGreetingNotice();
            nextAction = DateTime.UtcNow.AddSeconds(preferences.AnimationIntervalSeconds);
        }
        AnimationBoundary();
    }
    private void AnimationBoundary()
    {
        if (PuppetActive) { EndCrawl(true); PlayAnimation(animationPolicy.Find("待机呼吸休闲"), "PuppetIdle"); return; }
        if (ContinueCrawlAtBoundary()) return;
        if (FocusBoundary()) return;
        if (mimicActive) { PlayIdle(); return; } // in Delta Force she stays ready to mimic instead of wandering off
        if (exitAnimation || dragging || hiddenByUser || fullscreenHidden || companionSettings != null) { PlayIdle(); return; }
        if (edgeHide != null) { PlayIdle(); return; } // tucked away at a screen edge: just breathing
        if (IntentBoundary()) return;
        var local = DateTime.Now;
        var date = local.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        if (local.Hour == 23 && preferences.LastBrushDate != date)
        {
            preferences.LastBrushDate = date;
            SaveCompanion();
            PlayAnimation(animationPolicy.Find("晨间刷牙"), "Daily");
            return;
        }
        if (TryStartCrawlAtBoundary(false)) return;
        if (DateTime.UtcNow >= nextAction)
        {
            nextAction = DateTime.UtcNow.AddSeconds(preferences.AnimationIntervalSeconds * ActivityIntervalFactor);
            if (preferences.ActivityLevel != 0 && TryStartCrawlAtBoundary(true)) return; // 安静: no wandering crawls
            if (ActivityWander()) return; // 活泼: sometimes runs a little way
            if (ChooseActivityEvent() is { } rule) { StartAnimationEvent(rule); return; }
        }
        PlayIdle();
    }
    private void StartAnimationEvent(CompanionAnimationRule rule)
    {
        if (rule.MoveKind != null)
        {
            movementRule = rule; movementOrigin = new(Left, Top); movementStart = Left;
            // Pick a nearby destination using the visible body bounds, then restore the origin.
            Left -= 70 * preferences.Scale; ClampCompanion(); movementEnd = Left;
            if (Math.Abs(movementEnd - movementStart) < 15)
            { Left = movementStart + 70 * preferences.Scale; ClampCompanion(); movementEnd = Left; }
            Left = movementStart; movementMirrored = movementEnd > movementStart;
            PlayAnimation(rule, "Outbound", movementMirrored);
        }
        else PlayAnimation(rule, "Event");
    }
    private void MoveWithAnimation(double seconds)
    {
        if (movementRule == null || animationPhase is not ("Outbound" or "Return")) return;
        double lead = movementRule.MoveKind == "Run" ? 1.75 : 2;
        double tail = movementRule.MoveKind == "Run" ? 4.8 : 2;
        var fraction = Math.Clamp((seconds - lead) / (10 - lead - tail), 0, 1);
        Left = movementStart + (movementEnd - movementStart) * fraction;
    }
    private void CancelMovement() { movementRule = null; anchor = new(Left, Top); }
    private void ClickAnimation()
    {
        if (PuppetActive || !companionReady || exitAnimation) return;
        if (EggActive) { EggPoked(); return; } // the egg rocks
        if (EdgeClick()) return; // peeking from an edge: come back (or found in 捉迷藏)
        if (SneakCaught()) return; // caught sneaking a snack
        CancelMovement();
        StopTargetRun();
        Pop();
        if (PokeReaction()) return;
        PlayAnimation(ClickRule(out int zone), "Click"); // head, body and tail answer differently
        ClickChatter();
        PetEvent("click", ZoneNames[zone], ownReaction: true);
        BeginTargetSelection(); // the next click on the screen sends her there
    }
    private void FinishDragAnimation()
    {
        if (PuppetActive) return;
        CancelMovement();
        if (companionReady && !exitAnimation)
        {
            if (!PlayQueuedMcpAction())
                if (PuppetActive) PlayAnimation(animationPolicy.Find("待机呼吸休闲"), "PuppetIdle"); else PlayIdle();
        }
    }
    private void CompanionClosing(object? sender, CancelEventArgs e)
    {
        if (companionClosed) return;
        if (PuppetActive || exitReady || !companionReady) { modelInstaller?.RequestClose(); updateWindow?.RequestClose(); return; }
        e.Cancel = true;
        if (exitAnimation) return;
        exitAnimation = true; CancelMovement(); EndCrawl(true);
        LeaveKeyMouse(false); // she says goodbye with her own curtsy (键鼠陪伴 comes back next time)
        modelInstaller?.RequestClose();
        updateWindow?.RequestClose();
        speechRequestVersion++;
        dragging = false; ReleaseMouseCapture();
        companionSettings?.Close();
        brain.CancelGeneration(); EndModelSpeech();
        hiddenByUser = false; fullscreenHidden = false;
        // WPF is still inside Closing even when cancellation has been requested.
        // Defer showing a hidden pet until that event has returned.
        if (!IsVisible) Dispatcher.BeginInvoke(() => { if (!companionClosed && !exitReady) Show(); });
        videoPlayer!.Paused = false;
        PlayAnimation(animationPolicy.Find("女仆屈膝礼仪"), "Exit");
        ShowGreetingNotice(FarewellLine());
    }
}
