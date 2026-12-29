#if ANDROID
#nullable enable
using System.Diagnostics.CodeAnalysis;
using Android.Animation;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Views.Animations;
using Android.Widget;
using AndroidX.Activity;
using AndroidX.AppCompat.App;
using AndroidX.Core.View;
using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;
using AndroidAlertDialog = AndroidX.AppCompat.App.AlertDialog;
using AndroidColor = Android.Graphics.Color;
using AndroidOrientation = Android.Widget.Orientation;
using AndroidScrollView = global::Android.Widget.ScrollView;
using AndroidTypeface = global::Android.Graphics.Typeface;
using AndroidTypefaceStyle = global::Android.Graphics.TypefaceStyle;
using AndroidView = Android.Views.View;

namespace DaySeal.Mobile.Platforms.Android.Services;

/// <summary>
/// Dedicated full-screen reminder Activity launched via NotificationCompat.SetFullScreenIntent
/// when a scheduled DaySeal task alarm arrives (screen locked or unlocked). Supports Android 8.1+
/// SetShowWhenLocked/SetTurnScreenOn (including Vivo 1803 Funtouch OS 4.0) as well as API 24-26,
/// hardware-friendly 700ms Green->Black ACCEPT and Yellow->Red SKIP transitions, atomic state locks,
/// and live wall-clock remaining duration countdown upon acceptance.
/// </summary>
[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
[Activity(
    Enabled = true,
    Exported = false,
    LaunchMode = LaunchMode.SingleTop,
    ExcludeFromRecents = true,
    TaskAffinity = "",
    Theme = "@style/Maui.MainTheme.NoActionBar",
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public sealed class ReminderAlertActivity : AppCompatActivity
{
    private const int StageHoldDurationMs = 700;
    private const int SkippedNoticeHoldMs = 1050;

    private static readonly AndroidColor DeepBgTop = AndroidColor.Rgb(5, 9, 20);
    private static readonly AndroidColor DeepBgMid = AndroidColor.Rgb(10, 26, 48);
    private static readonly AndroidColor DeepBgBottom = AndroidColor.Rgb(6, 14, 28);
    private static readonly AndroidColor CardBg = AndroidColor.Rgb(17, 26, 43);
    private static readonly AndroidColor CardStroke = AndroidColor.Argb(58, 114, 215, 255);
    private static readonly AndroidColor SubtleText = AndroidColor.Rgb(158, 178, 204);
    private static readonly AndroidColor MutedText = AndroidColor.Rgb(111, 133, 163);
    private static readonly AndroidColor PrimaryText = AndroidColor.Rgb(244, 248, 255);
    private static readonly AndroidColor AccentBlue = AndroidColor.Rgb(114, 215, 255);
    private static readonly AndroidColor AccentMint = AndroidColor.Rgb(73, 225, 163);
    private static readonly AndroidColor AcceptRestingBg = AndroidColor.Rgb(19, 38, 64);
    private static readonly AndroidColor AcceptRestingStroke = AndroidColor.Argb(90, 114, 215, 255);
    private static readonly AndroidColor AcceptGreenBg = AndroidColor.ParseColor("#16A34A");
    private static readonly AndroidColor AcceptGreenGlow = AndroidColor.Argb(95, 22, 163, 74);
    private static readonly AndroidColor AcceptBlackBg = AndroidColor.ParseColor("#000000");
    private static readonly AndroidColor AcceptBlackStroke = AndroidColor.Argb(90, 255, 255, 255);
    private static readonly AndroidColor SkipRestingBg = AndroidColor.Rgb(23, 34, 51);
    private static readonly AndroidColor SkipRestingStroke = AndroidColor.Argb(60, 255, 255, 255);
    private static readonly AndroidColor SkipRestingText = AndroidColor.Rgb(220, 232, 247);
    private static readonly AndroidColor SkipYellowBg = AndroidColor.ParseColor("#FACC15");
    private static readonly AndroidColor SkipYellowGlow = AndroidColor.Argb(90, 250, 204, 21);
    private static readonly AndroidColor SkipDarkText = AndroidColor.ParseColor("#111111");
    private static readonly AndroidColor SkipRedBg = AndroidColor.ParseColor("#DC2626");
    private static readonly AndroidColor SkipRedGlow = AndroidColor.Argb(75, 220, 38, 38);

    private int _taskId;
    private bool _isSecond;
    private DaySealTask? _task;
    private bool _transitionActive;
    private bool _isFinishing;

    private TextView? _badgeLabel;
    private TextView? _titleLabel;
    private TextView? _scheduleChip;
    private TextView? _durationChip;
    private TextView? _notesLabel;
    private TextView? _promptLabel;

    private LinearLayout? _buttonsContainer;
    private FrameLayout? _acceptWrap;
    private AndroidView? _acceptGlowView;
    private LinearLayout? _acceptSurface;
    private AnimatedSymbolView? _acceptSymbol;
    private TextView? _acceptLabel;
    private GradientDrawable? _acceptBgDrawable;

    private FrameLayout? _skipWrap;
    private AndroidView? _skipGlowView;
    private LinearLayout? _skipSurface;
    private AnimatedSymbolView? _skipSymbol;
    private TextView? _skipLabel;
    private GradientDrawable? _skipBgDrawable;

    private LinearLayout? _activeCountdownCard;
    private TextView? _activeStatusLabel;
    private TextView? _countdownTextView;
    private TextView? _expectedEndTextView;

    private LinearLayout? _skippedBanner;
    private TextView? _skippedDetailLabel;

    private Handler? _countdownHandler;
    private Java.Lang.Runnable? _countdownRunnable;
    private readonly List<Animator> _runningAnimators = new();

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        ApplyLockScreenWakeFlags();
        base.OnCreate(savedInstanceState);
        SupportActionBar?.Hide();
        ConfigureSystemBars();

        _taskId = Intent?.GetIntExtra(AndroidReminderScheduler.ExtraTaskId, 0) ?? 0;
        _isSecond = Intent?.GetBooleanExtra(AndroidReminderScheduler.ExtraSecondReminder, false) ?? false;

        BuildContentLayout();
        RegisterBackCallback();

        DaySealReminderActions.TaskTransitionApplied += OnExternalTransitionApplied;
        AlarmReceiver.TimerCompleted += OnExternalTimerCompleted;

        LoadAndRenderTask();
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        Intent = intent;
        if (intent == null || _transitionActive) return;

        var incomingId = intent.GetIntExtra(AndroidReminderScheduler.ExtraTaskId, 0);
        if (incomingId > 0) _taskId = incomingId;
        _isSecond = intent.GetBooleanExtra(AndroidReminderScheduler.ExtraSecondReminder, false);

        ApplyLockScreenWakeFlags();
        LoadAndRenderTask();
    }

    protected override void OnResume()
    {
        base.OnResume();
        if (!_transitionActive)
        {
            LoadAndRenderTask();
        }
        StartCountdownTickerIfNeeded();
    }

    protected override void OnPause()
    {
        StopCountdownTicker();
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        _isFinishing = true;
        StopCountdownTicker();
        CancelRunningAnimators();
        DaySealReminderActions.TaskTransitionApplied -= OnExternalTransitionApplied;
        AlarmReceiver.TimerCompleted -= OnExternalTimerCompleted;
        base.OnDestroy();
    }

    private void ApplyLockScreenWakeFlags()
    {
        try
        {
#pragma warning disable CA1416
            if (Build.VERSION.SdkInt >= BuildVersionCodes.OMr1)
            {
                SetShowWhenLocked(true);
                SetTurnScreenOn(true);
            }
            else
            {
#pragma warning disable CS0618, CA1422
                Window?.AddFlags(
                    WindowManagerFlags.ShowWhenLocked |
                    WindowManagerFlags.TurnScreenOn);
#pragma warning restore CS0618, CA1422
            }
#pragma warning restore CA1416
            Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
        }
        catch { }
    }

    private void ConfigureSystemBars()
    {
        try
        {
            if (Window == null) return;
#pragma warning disable CA1422
            Window.SetStatusBarColor(DeepBgTop);
            Window.SetNavigationBarColor(DeepBgBottom);
#pragma warning restore CA1422
            var controller = WindowCompat.GetInsetsController(Window, Window.DecorView);
            if (controller != null)
            {
                controller.AppearanceLightStatusBars = false;
                controller.AppearanceLightNavigationBars = false;
            }
        }
        catch { }
    }

    private void RegisterBackCallback()
    {
        OnBackPressedDispatcher.AddCallback(this, new ReminderBackPressedCallback(this));
    }

    private sealed class ReminderBackPressedCallback : OnBackPressedCallback
    {
        private readonly ReminderAlertActivity _owner;
        public ReminderBackPressedCallback(ReminderAlertActivity owner) : base(true) => _owner = owner;
        public override void HandleOnBackPressed()
        {
            if (!_owner._transitionActive)
                _owner.Finish();
        }
    }

    private int Dp(int dp) => (int)Math.Round(TypedValue.ApplyDimension(
        ComplexUnitType.Dip, dp, Resources?.DisplayMetrics));

    private void BuildContentLayout()
    {
        var rootBg = new GradientDrawable(
            GradientDrawable.Orientation.TlBr,
            new[] { DeepBgTop.ToArgb(), DeepBgMid.ToArgb(), DeepBgBottom.ToArgb() });

        var scroll = new AndroidScrollView(this)
        {
            FillViewport = true,
            VerticalScrollBarEnabled = false,
            Background = rootBg
        };
        scroll.SetFitsSystemWindows(true);

        var outer = new LinearLayout(this)
        {
            Orientation = AndroidOrientation.Vertical
        };
        outer.SetGravity(GravityFlags.Center);
        outer.SetPadding(Dp(20), Dp(24), Dp(20), Dp(28));

        var maxCol = new LinearLayout(this)
        {
            Orientation = AndroidOrientation.Vertical
        };
        maxCol.SetGravity(GravityFlags.CenterHorizontal);
        var colLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        maxCol.LayoutParameters = colLp;

        // Top Eyebrow Badge
        var badgeDrawable = new GradientDrawable();
        badgeDrawable.SetColor(AndroidColor.Argb(34, 114, 215, 255));
        badgeDrawable.SetStroke(Dp(1), AndroidColor.Argb(90, 114, 215, 255));
        badgeDrawable.SetCornerRadius(Dp(50));

        _badgeLabel = new TextView(this)
        {
            Text = "● SCHEDULED TASK REMINDER",
            TextSize = 11f,
            Background = badgeDrawable
        };
        _badgeLabel.SetTextColor(AccentBlue);
        _badgeLabel.SetTypeface(null, AndroidTypefaceStyle.Bold);
        _badgeLabel.LetterSpacing = 0.08f;
        _badgeLabel.SetPadding(Dp(14), Dp(7), Dp(14), Dp(7));
        var badgeLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            BottomMargin = Dp(18)
        };
        maxCol.AddView(_badgeLabel, badgeLp);

        // Main Task Card
        var cardBg = new GradientDrawable();
        cardBg.SetColor(CardBg);
        cardBg.SetStroke(Dp(1), CardStroke);
        cardBg.SetCornerRadius(Dp(24));

        var card = new LinearLayout(this)
        {
            Orientation = AndroidOrientation.Vertical,
            Background = cardBg
        };
        card.SetPadding(Dp(22), Dp(24), Dp(22), Dp(24));
        var cardLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        maxCol.AddView(card, cardLp);

        _titleLabel = new TextView(this)
        {
            Text = "Task Reminder",
            TextSize = 25f
        };
        _titleLabel.SetTextColor(PrimaryText);
        _titleLabel.SetTypeface(null, AndroidTypefaceStyle.Bold);
        _titleLabel.SetLineSpacing(Dp(4), 1.0f);
        card.AddView(_titleLabel, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            BottomMargin = Dp(12)
        });

        // Chips row (Scheduled Time + Configured Duration)
        var metaRow = new LinearLayout(this) { Orientation = AndroidOrientation.Horizontal };
        metaRow.SetGravity(GravityFlags.CenterVertical);

        var schedBg = new GradientDrawable();
        schedBg.SetColor(AndroidColor.Rgb(22, 41, 68));
        schedBg.SetCornerRadius(Dp(10));
        _scheduleChip = new TextView(this)
        {
            Text = "5:00 PM",
            TextSize = 13f,
            Background = schedBg
        };
        _scheduleChip.SetTextColor(AccentBlue);
        _scheduleChip.SetTypeface(null, AndroidTypefaceStyle.Bold);
        _scheduleChip.SetPadding(Dp(12), Dp(7), Dp(12), Dp(7));
        metaRow.AddView(_scheduleChip, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            RightMargin = Dp(8)
        });

        var durBg = new GradientDrawable();
        durBg.SetColor(AndroidColor.Rgb(19, 52, 46));
        durBg.SetCornerRadius(Dp(10));
        _durationChip = new TextView(this)
        {
            Text = "30 min focus",
            TextSize = 13f,
            Background = durBg
        };
        _durationChip.SetTextColor(AccentMint);
        _durationChip.SetTypeface(null, AndroidTypefaceStyle.Bold);
        _durationChip.SetPadding(Dp(12), Dp(7), Dp(12), Dp(7));
        metaRow.AddView(_durationChip, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));

        card.AddView(metaRow, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            BottomMargin = Dp(14)
        });

        _notesLabel = new TextView(this)
        {
            TextSize = 14f,
            Visibility = ViewStates.Gone
        };
        _notesLabel.SetTextColor(SubtleText);
        _notesLabel.SetLineSpacing(Dp(3), 1.0f);
        card.AddView(_notesLabel, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            BottomMargin = Dp(14)
        });

        _promptLabel = new TextView(this)
        {
            Text = "Your countdown begins only when you tap ACCEPT.",
            TextSize = 13f
        };
        _promptLabel.SetTextColor(MutedText);
        card.AddView(_promptLabel, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            BottomMargin = Dp(20)
        });

        // Action Buttons Group (Accept + Skip)
        _buttonsContainer = new LinearLayout(this) { Orientation = AndroidOrientation.Vertical };
        (_acceptWrap, _acceptGlowView, _acceptSurface, _acceptSymbol, _acceptLabel, _acceptBgDrawable) =
            BuildAnimatedActionButton("ACCEPT", AcceptRestingBg, AcceptRestingStroke, AndroidColor.White, AcceptGreenGlow);
        _acceptSurface.Click += async (_, _) => await HandleAcceptClickedAsync();
        _buttonsContainer.AddView(_acceptWrap, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            BottomMargin = Dp(12)
        });

        (_skipWrap, _skipGlowView, _skipSurface, _skipSymbol, _skipLabel, _skipBgDrawable) =
            BuildAnimatedActionButton("SKIP", SkipRestingBg, SkipRestingStroke, SkipRestingText, SkipYellowGlow);
        _skipSurface.Click += async (_, _) => await HandleSkipClickedAsync();
        _buttonsContainer.AddView(_skipWrap, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        card.AddView(_buttonsContainer, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // Live Active Countdown Section (hidden until Accepted)
        var countdownBg = new GradientDrawable();
        countdownBg.SetColor(AndroidColor.Rgb(14, 34, 48));
        countdownBg.SetStroke(Dp(1), AndroidColor.Argb(90, 73, 225, 163));
        countdownBg.SetCornerRadius(Dp(18));

        _activeCountdownCard = new LinearLayout(this)
        {
            Orientation = AndroidOrientation.Vertical,
            Background = countdownBg,
            Visibility = ViewStates.Gone
        };
        _activeCountdownCard.SetGravity(GravityFlags.CenterHorizontal);
        _activeCountdownCard.SetPadding(Dp(18), Dp(20), Dp(18), Dp(18));

        _activeStatusLabel = new TextView(this)
        {
            Text = "● TASK IN PROGRESS",
            TextSize = 11f
        };
        _activeStatusLabel.SetTextColor(AccentMint);
        _activeStatusLabel.SetTypeface(null, AndroidTypefaceStyle.Bold);
        _activeStatusLabel.LetterSpacing = 0.08f;
        _activeCountdownCard.AddView(_activeStatusLabel);

        _countdownTextView = new TextView(this)
        {
            Text = "30:00",
            TextSize = 44f
        };
        _countdownTextView.SetTextColor(PrimaryText);
        _countdownTextView.SetTypeface(AndroidTypeface.Monospace, AndroidTypefaceStyle.Bold);
        _activeCountdownCard.AddView(_countdownTextView, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = Dp(6),
            BottomMargin = Dp(4)
        });

        _expectedEndTextView = new TextView(this)
        {
            Text = "Ends at 5:30 PM",
            TextSize = 13f
        };
        _expectedEndTextView.SetTextColor(SubtleText);
        _activeCountdownCard.AddView(_expectedEndTextView, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            BottomMargin = Dp(16)
        });

        var secondaryRow = new LinearLayout(this) { Orientation = AndroidOrientation.Horizontal };
        secondaryRow.SetGravity(GravityFlags.Center);

        var openFocusBtn = BuildFooterChipButton("Open Focus Mode", AndroidColor.Rgb(22, 54, 78), AccentBlue, () => OpenFocusInMainActivity());
        var dismissScreenBtn = BuildFooterChipButton("Close Alert", AndroidColor.Rgb(25, 36, 54), SubtleText, () => Finish());
        secondaryRow.AddView(openFocusBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f) { RightMargin = Dp(8) });
        secondaryRow.AddView(dismissScreenBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        _activeCountdownCard.AddView(secondaryRow, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        card.AddView(_activeCountdownCard, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = Dp(16)
        });

        // Skipped Confirmation Section
        var skipBannerBg = new GradientDrawable();
        skipBannerBg.SetColor(AndroidColor.Rgb(48, 22, 30));
        skipBannerBg.SetStroke(Dp(1), AndroidColor.Argb(100, 220, 38, 38));
        skipBannerBg.SetCornerRadius(Dp(16));

        _skippedBanner = new LinearLayout(this)
        {
            Orientation = AndroidOrientation.Vertical,
            Background = skipBannerBg,
            Visibility = ViewStates.Gone
        };
        _skippedBanner.SetGravity(GravityFlags.CenterHorizontal);
        _skippedBanner.SetPadding(Dp(16), Dp(14), Dp(16), Dp(14));

        _skippedDetailLabel = new TextView(this)
        {
            Text = "Task skipped · Future reminders cancelled.",
            TextSize = 13f,
            Gravity = GravityFlags.CenterHorizontal
        };
        _skippedDetailLabel.SetTextColor(AndroidColor.Rgb(254, 202, 202));
        _skippedBanner.AddView(_skippedDetailLabel);

        var closeAfterSkipBtn = BuildFooterChipButton("Close", AndroidColor.Rgb(34, 24, 34), PrimaryText, () => Finish());
        _skippedBanner.AddView(closeAfterSkipBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = Dp(10)
        });
        card.AddView(_skippedBanner, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = Dp(14)
        });

        outer.AddView(maxCol);
        scroll.AddView(outer);
        SetContentView(scroll);
    }

    private (
        FrameLayout Wrap,
        AndroidView GlowView,
        LinearLayout Surface,
        AnimatedSymbolView Symbol,
        TextView Label,
        GradientDrawable SurfaceBg) BuildAnimatedActionButton(
            string text,
            AndroidColor restingBg,
            AndroidColor restingStroke,
            AndroidColor restingText,
            AndroidColor glowColor)
    {
        var wrap = new FrameLayout(this);
        int haloInset = Dp(6);

        var glowDrawable = new GradientDrawable();
        glowDrawable.SetColor(glowColor);
        glowDrawable.SetCornerRadius(Dp(20));

        var glowView = new AndroidView(this)
        {
            Background = glowDrawable,
            Alpha = 0f
        };
        wrap.AddView(glowView, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(60) + haloInset * 2));

        var surfaceBg = new GradientDrawable();
        surfaceBg.SetColor(restingBg);
        surfaceBg.SetStroke(Dp(1), restingStroke);
        surfaceBg.SetCornerRadius(Dp(16));

        var surface = new LinearLayout(this)
        {
            Orientation = AndroidOrientation.Horizontal,
            Background = surfaceBg,
            Clickable = true,
            Focusable = true
        };
        surface.SetGravity(GravityFlags.Center);
        surface.SetPadding(Dp(18), Dp(15), Dp(18), Dp(15));
        if (Build.VERSION.SdkInt >= BuildVersionCodes.Lollipop)
            surface.Elevation = Dp(2);

        var symbol = new AnimatedSymbolView(this) { Visibility = ViewStates.Gone };
        surface.AddView(symbol, new LinearLayout.LayoutParams(Dp(22), Dp(22)) { RightMargin = Dp(10) });

        var label = new TextView(this)
        {
            Text = text,
            TextSize = 16f
        };
        label.SetTextColor(restingText);
        label.SetTypeface(null, AndroidTypefaceStyle.Bold);
        label.LetterSpacing = 0.06f;
        surface.AddView(label, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));

        var surfaceLp = new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(60))
        {
            TopMargin = haloInset,
            BottomMargin = haloInset,
            LeftMargin = haloInset,
            RightMargin = haloInset
        };
        wrap.AddView(surface, surfaceLp);

        return (wrap, glowView, surface, symbol, label, surfaceBg);
    }

    private TextView BuildFooterChipButton(string text, AndroidColor bgColor, AndroidColor fgColor, Action onClick)
    {
        var bg = new GradientDrawable();
        bg.SetColor(bgColor);
        bg.SetStroke(Dp(1), AndroidColor.Argb(45, 255, 255, 255));
        bg.SetCornerRadius(Dp(12));

        var btn = new TextView(this)
        {
            Text = text,
            TextSize = 13f,
            Background = bg,
            Gravity = GravityFlags.Center,
            Clickable = true,
            Focusable = true
        };
        btn.SetTextColor(fgColor);
        btn.SetTypeface(null, AndroidTypefaceStyle.Bold);
        btn.SetPadding(Dp(14), Dp(11), Dp(14), Dp(11));
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private void LoadAndRenderTask()
    {
        if (_taskId <= 0)
        {
            _titleLabel!.Text = "Task Not Found";
            _promptLabel!.Text = "This reminder reference is no longer valid.";
            SetButtonsEnabled(false);
            return;
        }

        _task = DaySealTaskStorage.Find(_taskId);
        if (_task == null)
        {
            _titleLabel!.Text = "Task Removed";
            _promptLabel!.Text = "This task was deleted from your schedule.";
            _buttonsContainer!.Visibility = ViewStates.Gone;
            return;
        }

        _badgeLabel!.Text = _isSecond ? "● 5-MIN REPEAT REMINDER" : "● SCHEDULED TASK REMINDER";
        _titleLabel!.Text = _task.Name;
        _scheduleChip!.Text = $"Scheduled {_task.ReminderDisplay}";
        var mins = _task.TotalDurationMinutes > 0 ? _task.TotalDurationMinutes : 30;
        _durationChip!.Text = $"{mins} min focus";

        if (!string.IsNullOrWhiteSpace(_task.Notes))
        {
            _notesLabel!.Text = _task.Notes;
            _notesLabel.Visibility = ViewStates.Visible;
        }
        else
        {
            _notesLabel!.Visibility = ViewStates.Gone;
        }

        if (_task.Done)
        {
            ShowTerminalState("● TASK COMPLETED", "This task has already been completed.");
            return;
        }

        if (_task.Dismissed)
        {
            ApplyImmediateSkippedLook(_task.SkippedAt);
            return;
        }

        if (_task.IsMissed)
        {
            ShowTerminalState("● WINDOW EXPIRED", "The reminder window expired without acceptance. Reopen DaySeal to reschedule.");
            return;
        }

        if (_task.Accepted || _task.IsTimerRunning)
        {
            ApplyImmediateAcceptedCountdown(_task);
            return;
        }

        _promptLabel!.Text = $"Configured duration: {mins}m · Tap ACCEPT to begin countdown now, or SKIP.";
        _buttonsContainer!.Visibility = ViewStates.Visible;
        _activeCountdownCard!.Visibility = ViewStates.Gone;
        _skippedBanner!.Visibility = ViewStates.Gone;
        SetButtonsEnabled(true);
    }

    private void ShowTerminalState(string badgeText, string message)
    {
        _badgeLabel!.Text = badgeText;
        _promptLabel!.Text = message;
        _buttonsContainer!.Visibility = ViewStates.Gone;
        _activeCountdownCard!.Visibility = ViewStates.Gone;
        _skippedBanner!.Visibility = ViewStates.Visible;
        _skippedDetailLabel!.Text = message;
        ReleaseKeepScreenOn();
    }

    private void SetButtonsEnabled(bool enabled)
    {
        if (_acceptSurface != null)
        {
            _acceptSurface.Enabled = enabled;
            _acceptSurface.Clickable = enabled;
        }
        if (_skipSurface != null)
        {
            _skipSurface.Enabled = enabled;
            _skipSurface.Clickable = enabled;
        }
    }

    private async Task HandleAcceptClickedAsync()
    {
        if (_transitionActive || _isFinishing || _acceptSurface == null || _acceptBgDrawable == null || _acceptLabel == null)
            return;

        _transitionActive = true;
        SetButtonsEnabled(false);

        try
        {
            // Keep Skip visually distinct and subtle without recoloring its background
            _skipWrap?.Animate()?.Alpha(0.45f).SetDuration(150).Start();

            try
            {
                // Stage 1: Press-down + Green (#16A34A) with soft glow, held ~700ms
                _acceptLabel.SetTextColor(AndroidColor.White);
                await RunScalePressAsync(_acceptWrap!);
                AnimateSurfaceColor(_acceptBgDrawable, AcceptRestingBg, AcceptGreenBg, 140);
                _acceptBgDrawable.SetStroke(Dp(1), AndroidColor.Argb(160, 73, 225, 163));
                UpdateGlowColor(_acceptGlowView!, AcceptGreenGlow);
                _acceptGlowView?.Animate()?.Alpha(1f).SetDuration(150).Start();

                await Task.Delay(StageHoldDurationMs);

                // Stage 2: Smooth transition Green (#16A34A) -> Black (#000000), white text, Checkmark + ACCEPTED
                AnimateSurfaceColor(_acceptBgDrawable, AcceptGreenBg, AcceptBlackBg, 260);
                _acceptBgDrawable.SetStroke(Dp(1), AcceptBlackStroke);
                _acceptGlowView?.Animate()?.Alpha(0.28f).SetDuration(260).Start();
                _acceptLabel.Text = "ACCEPTED";
                _acceptSymbol?.SetStrokeColor(AndroidColor.White);
                _acceptSymbol?.Reveal(ReminderSymbolKind.Checkmark, 280);
                _acceptWrap?.Animate()?.ScaleX(1f).ScaleY(1f).SetDuration(160).SetInterpolator(new DecelerateInterpolator()).Start();

                await Task.Delay(240);
            }
            catch
            {
                // Animation failure must never block Accept commit
            }

            // Stage 3: Atomic commit + silence ringtone + cancel pre-accept reminders + start countdown
            var appContext = ApplicationContext ?? this;
            var transition = await Task.Run(() => DaySealReminderActions.AcceptTask(appContext, _taskId, stopRingtone: true));

            if (transition.Outcome is ReminderTransitionOutcome.Applied or ReminderTransitionOutcome.AlreadyInState && transition.Task != null)
            {
                _task = transition.Task;
                RevealActiveCountdownPanel(_task);
            }
            else
            {
                ResetButtonsVisualState();
                ShowActionErrorAlert("Could Not Accept Task", transition.ErrorMessage);
                LoadAndRenderTask();
            }
        }
        finally
        {
            _transitionActive = false;
        }
    }

    private async Task HandleSkipClickedAsync()
    {
        if (_transitionActive || _isFinishing || _skipSurface == null || _skipBgDrawable == null || _skipLabel == null)
            return;

        _transitionActive = true;
        SetButtonsEnabled(false);

        try
        {
            // Keep Accept button untouched visually (only dimmed slightly to show lock)
            _acceptWrap?.Animate()?.Alpha(0.45f).SetDuration(150).Start();

            try
            {
                // Stage 1: Press-down + Yellow (#FACC15), dark text (#111111), subtle yellow highlight, held ~700ms
                await RunScalePressAsync(_skipWrap!);
                AnimateSurfaceColor(_skipBgDrawable, SkipRestingBg, SkipYellowBg, 140);
                AnimateTextColor(_skipLabel, SkipRestingText, SkipDarkText, 140);
                _skipBgDrawable.SetStroke(Dp(1), AndroidColor.Argb(180, 253, 224, 71));
                UpdateGlowColor(_skipGlowView!, SkipYellowGlow);
                _skipGlowView?.Animate()?.Alpha(1f).SetDuration(150).Start();

                await Task.Delay(StageHoldDurationMs);

                // Stage 2: Smooth transition Yellow (#FACC15) -> Red (#DC2626), White text (#FFFFFF), Cross + SKIPPED
                AnimateSurfaceColor(_skipBgDrawable, SkipYellowBg, SkipRedBg, 260);
                AnimateTextColor(_skipLabel, SkipDarkText, AndroidColor.White, 240);
                _skipBgDrawable.SetStroke(Dp(1), AndroidColor.Argb(160, 252, 165, 165));
                UpdateGlowColor(_skipGlowView!, SkipRedGlow);
                _skipGlowView?.Animate()?.Alpha(0.45f).SetDuration(260).Start();
                _skipLabel.Text = "SKIPPED";
                _skipSymbol?.SetStrokeColor(AndroidColor.White);
                _skipSymbol?.Reveal(ReminderSymbolKind.Cross, 280);
                _skipWrap?.Animate()?.ScaleX(1f).ScaleY(1f).SetDuration(160).SetInterpolator(new DecelerateInterpolator()).Start();
            }
            catch
            {
                // Animation failure must never block Skip commit
            }

            // Stage 3: Persist skipped timestamp, cancel alarms, silence ringtone
            var appContext = ApplicationContext ?? this;
            var transition = await Task.Run(() => DaySealReminderActions.SkipTask(appContext, _taskId, allowSkipIfActive: false, stopRingtone: true));

            if (transition.Outcome is ReminderTransitionOutcome.Applied or ReminderTransitionOutcome.AlreadyInState)
            {
                _task = transition.Task;
                ReleaseKeepScreenOn();
                _badgeLabel!.Text = "● TASK SKIPPED";
                if (_skippedDetailLabel != null)
                {
                    var skippedAtText = (_task?.SkippedAt ?? DateTimeOffset.Now).ToLocalTime().ToString("h:mm tt");
                    _skippedDetailLabel.Text = $"Skipped at {skippedAtText} · All future reminders cancelled.";
                }
                if (_skippedBanner != null)
                {
                    _skippedBanner.Alpha = 0f;
                    _skippedBanner.Visibility = ViewStates.Visible;
                    _skippedBanner.Animate()?.Alpha(1f).SetDuration(220).Start();
                }

                // Hold red "SKIPPED" state clearly so user sees visual confirmation, then close cleanly
                await Task.Delay(SkippedNoticeHoldMs);
                if (!_isFinishing && !IsFinishing && !IsDestroyed)
                {
                    Finish();
                }
            }
            else
            {
                ResetButtonsVisualState();
                ShowActionErrorAlert("Could Not Skip Task", transition.ErrorMessage);
                LoadAndRenderTask();
            }
        }
        finally
        {
            _transitionActive = false;
        }
    }

    private void ApplyImmediateAcceptedCountdown(DaySealTask task)
    {
        if (_acceptBgDrawable != null && _acceptLabel != null)
        {
            _acceptBgDrawable.SetColor(AcceptBlackBg);
            _acceptBgDrawable.SetStroke(Dp(1), AcceptBlackStroke);
            _acceptLabel.SetTextColor(AndroidColor.White);
            _acceptLabel.Text = "ACCEPTED";
            _acceptSymbol?.Reveal(ReminderSymbolKind.Checkmark, 1);
        }
        SetButtonsEnabled(false);
        if (_skipWrap != null) _skipWrap.Visibility = ViewStates.Gone;
        RevealActiveCountdownPanel(task);
    }

    private void ApplyImmediateSkippedLook(DateTimeOffset? skippedAt)
    {
        if (_skipBgDrawable != null && _skipLabel != null)
        {
            _skipBgDrawable.SetColor(SkipRedBg);
            _skipLabel.SetTextColor(AndroidColor.White);
            _skipLabel.Text = "SKIPPED";
            _skipSymbol?.Reveal(ReminderSymbolKind.Cross, 1);
        }
        SetButtonsEnabled(false);
        if (_acceptWrap != null) _acceptWrap.Visibility = ViewStates.Gone;
        _badgeLabel!.Text = "● TASK SKIPPED";
        _activeCountdownCard!.Visibility = ViewStates.Gone;
        _skippedBanner!.Visibility = ViewStates.Visible;
        if (skippedAt.HasValue)
            _skippedDetailLabel!.Text = $"Skipped at {skippedAt.Value.ToLocalTime():h:mm tt} · All future reminders cancelled.";
        ReleaseKeepScreenOn();
    }

    private void RevealActiveCountdownPanel(DaySealTask task)
    {
        _badgeLabel!.Text = "● ACCEPTED · IN PROGRESS";
        _promptLabel!.Text = "Focus timer started automatically. Closing this alert keeps your timer running.";
        _skipWrap!.Visibility = ViewStates.Gone;

        if (_activeCountdownCard != null)
        {
            _activeCountdownCard.Alpha = 0f;
            _activeCountdownCard.TranslationY = Dp(10);
            _activeCountdownCard.Visibility = ViewStates.Visible;
            _activeCountdownCard.Animate()?
                .Alpha(1f)
                .TranslationY(0f)
                .SetDuration(260)
                .SetInterpolator(new DecelerateInterpolator(1.4f))
                .Start();
        }

        UpdateCountdownDisplay(task);
        StartCountdownTickerIfNeeded();
        ReleaseKeepScreenOn();
    }

    private void StartCountdownTickerIfNeeded()
    {
        StopCountdownTicker();
        if (_task == null || !_task.IsTimerRunning || _task.Done) return;

        _countdownHandler = new Handler(Looper.MainLooper!);
        _countdownRunnable = new Java.Lang.Runnable(() =>
        {
            if (_isFinishing || IsFinishing || IsDestroyed) return;
            var latest = DaySealTaskStorage.Find(_taskId);
            if (latest == null) return;
            _task = latest;
            UpdateCountdownDisplay(latest);

            if (latest.IsTimerRunning && !latest.Done && latest.GetRemainingTime() > TimeSpan.Zero)
            {
                _countdownHandler?.PostDelayed(_countdownRunnable!, 250);
            }
            else if (latest.Done)
            {
                ShowTerminalState("● TASK COMPLETED", $"'{latest.Name}' focus duration completed!");
            }
        });
        _countdownHandler.PostDelayed(_countdownRunnable, 250);
    }

    private void StopCountdownTicker()
    {
        try
        {
            if (_countdownHandler != null && _countdownRunnable != null)
                _countdownHandler.RemoveCallbacks(_countdownRunnable);
        }
        catch { }
        _countdownRunnable = null;
        _countdownHandler = null;
    }

    private void UpdateCountdownDisplay(DaySealTask task)
    {
        if (_countdownTextView == null || _expectedEndTextView == null) return;
        _countdownTextView.Text = task.FormattedRemainingTime;
        _expectedEndTextView.Text = task.TimerTargetEndTime.HasValue
            ? $"Ends at {task.TimerTargetEndTime.Value.ToLocalTime():h:mm:ss tt}"
            : $"{task.TotalDurationMinutes}m duration";
    }

    private void ResetButtonsVisualState()
    {
        _acceptWrap?.Animate()?.Alpha(1f).ScaleX(1f).ScaleY(1f).SetDuration(120).Start();
        _skipWrap?.Animate()?.Alpha(1f).ScaleX(1f).ScaleY(1f).SetDuration(120).Start();
        if (_acceptGlowView != null) _acceptGlowView.Alpha = 0f;
        if (_skipGlowView != null) _skipGlowView.Alpha = 0f;
        if (_acceptSymbol != null) _acceptSymbol.Visibility = ViewStates.Gone;
        if (_skipSymbol != null) _skipSymbol.Visibility = ViewStates.Gone;
        _acceptBgDrawable?.SetColor(AcceptRestingBg);
        _acceptBgDrawable?.SetStroke(Dp(1), AcceptRestingStroke);
        _acceptLabel?.SetTextColor(AndroidColor.White);
        if (_acceptLabel != null) _acceptLabel.Text = "ACCEPT";

        _skipBgDrawable?.SetColor(SkipRestingBg);
        _skipBgDrawable?.SetStroke(Dp(1), SkipRestingStroke);
        _skipLabel?.SetTextColor(SkipRestingText);
        if (_skipLabel != null) _skipLabel.Text = "SKIP";
        SetButtonsEnabled(true);
    }

    private async Task RunScalePressAsync(AndroidView target)
    {
        target.Animate()?.ScaleX(0.95f).ScaleY(0.95f).SetDuration(85).SetInterpolator(new DecelerateInterpolator()).Start();
        await Task.Delay(85);
        target.Animate()?.ScaleX(0.985f).ScaleY(0.985f).SetDuration(105).SetInterpolator(new DecelerateInterpolator()).Start();
    }

    private void AnimateSurfaceColor(GradientDrawable drawable, AndroidColor from, AndroidColor to, int durationMs)
    {
        var anim = ValueAnimator.OfObject(new ArgbEvaluator(), from.ToArgb(), to.ToArgb());
        if (anim == null)
        {
            drawable.SetColor(to);
            return;
        }
        anim.SetDuration(durationMs);
        anim.SetInterpolator(new AccelerateDecelerateInterpolator());
        anim.Update += (_, e) =>
        {
            if (e.Animation?.AnimatedValue is Java.Lang.Integer val)
                drawable.SetColor(val.IntValue());
        };
        _runningAnimators.Add(anim);
        anim.Start();
    }

    private void AnimateTextColor(TextView view, AndroidColor from, AndroidColor to, int durationMs)
    {
        var anim = ValueAnimator.OfObject(new ArgbEvaluator(), from.ToArgb(), to.ToArgb());
        if (anim == null)
        {
            view.SetTextColor(to);
            return;
        }
        anim.SetDuration(durationMs);
        anim.SetInterpolator(new AccelerateDecelerateInterpolator());
        anim.Update += (_, e) =>
        {
            if (e.Animation?.AnimatedValue is Java.Lang.Integer val)
                view.SetTextColor(new AndroidColor(val.IntValue()));
        };
        _runningAnimators.Add(anim);
        anim.Start();
    }

    private static void UpdateGlowColor(AndroidView glowView, AndroidColor color)
    {
        if (glowView.Background is GradientDrawable gd)
            gd.SetColor(color);
    }

    private void CancelRunningAnimators()
    {
        foreach (var anim in _runningAnimators)
        {
            try
            {
                anim.Cancel();
                anim.Dispose();
            }
            catch { }
        }
        _runningAnimators.Clear();
    }

    private void ReleaseKeepScreenOn()
    {
        try { Window?.ClearFlags(WindowManagerFlags.KeepScreenOn); } catch { }
    }

    private void ShowActionErrorAlert(string title, string message)
    {
        if (_isFinishing || IsFinishing || IsDestroyed) return;
        new AndroidAlertDialog.Builder(this)
            .SetTitle(title)
            ?.SetMessage(string.IsNullOrWhiteSpace(message) ? "Unable to complete action." : message)
            ?.SetPositiveButton("OK", (_, _) => { })
            ?.Show();
    }

    private void OpenFocusInMainActivity()
    {
        var openIntent = new Intent(this, typeof(global::DaySeal.Mobile.MainActivity));
        openIntent.SetPackage(PackageName);
        openIntent.SetAction(Intent.ActionMain);
        openIntent.AddCategory(Intent.CategoryLauncher);
        if (_taskId > 0)
            openIntent.PutExtra(AndroidReminderScheduler.ExtraTaskId, _taskId);
        openIntent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        StartActivity(openIntent);
        Finish();
    }

    private void OnExternalTransitionApplied(int taskId, string kind)
    {
        if (taskId != _taskId || _isFinishing || IsFinishing || IsDestroyed) return;
        RunOnUiThread(() =>
        {
            if (_transitionActive || _isFinishing || IsFinishing || IsDestroyed) return;
            LoadAndRenderTask();
        });
    }

    private void OnExternalTimerCompleted(int taskId)
    {
        if (taskId != _taskId || _isFinishing || IsFinishing || IsDestroyed) return;
        RunOnUiThread(() =>
        {
            if (_isFinishing || IsFinishing || IsDestroyed) return;
            LoadAndRenderTask();
        });
    }
}
#endif
