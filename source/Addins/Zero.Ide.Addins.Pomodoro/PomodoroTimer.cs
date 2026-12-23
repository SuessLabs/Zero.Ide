// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading.Tasks;
using Lite.StateMachine;

namespace Zero.Ide.Addins.Pomodoro;

/// <summary>Represents the current phase of a focus timer cycle state machine.</summary>
/// <remarks>Includes the following phases: Idle, Focus, ShortBreak, LongBreak, and Paused.</remarks>
internal enum PhaseState
{
  Idle, // Idle phase (no timer running)
  Focus, // Focus phase (25 minutes)
  ShortBreak, // Short break phase (5 minutes)
  LongBreak, // Long break phase (15 minutes)
  Paused, // Paused phase (timer is paused, can resume to previous phase)
}

/// <summary>Actions that control the timer's workflow, including starting a session, taking short or long breaks, pausing, resuming, and stopping.</summary>
/// <remarks>Used to indicate which operation to apply to the timer state.</remarks>
internal enum TimerAction
{
  Start,
  ShortBreak,
  LongBreak,
  Pause,
  Resume,
  Stop
}

internal sealed class PomodoroTimer(TimeProvider clock)
{
  public const int DurationFocus = 25;
  public const int DurationLongBreak = 15;
  public const int DurationShortBreak = 5;

  private const string PausedSymbol = "\u23F8";

  private TimeSpan _remaining;
  private PhaseState _resumePhase;
  private long _started;
  private bool _transitioning;

  public TimeSpan Remaining
  {
    get
    {
      var time = Running ? _remaining - clock.GetElapsedTime(_started) : _remaining;
      return time > TimeSpan.Zero ? time : TimeSpan.Zero;
    }
  }

  /// <summary>Gets a value indicating whether the timer is currently in an active phase.</summary>
  public bool Running => State is PhaseState.Focus or PhaseState.ShortBreak or PhaseState.LongBreak;

  /// <summary>Gets the current phase.</summary>
  /// <remarks>The value is updated internally.</remarks>
  public PhaseState State { get; private set; }

  /// <summary>Gets the current timer status text for display.</summary>
  /// <remarks>Returns "Pomodoro" when idle; otherwise show the remaining time in mm:ss format. Prefixes paused state with "⏸ ".</remarks>
  public string Status
  {
    get
    {
      if (State == PhaseState.Idle)
        return "Pomodoro";

      var seconds = (int)Math.Ceiling(Remaining.TotalSeconds);
      var time = $"{seconds / 60:00}:{seconds % 60:00}";
      string paused = $"{PausedSymbol} {time}";

      return State == PhaseState.Paused ? paused : time;
    }
  }

  /// <summary>Applies the specified timer action asynchronously.</summary>
  /// <param name="action">The action to apply to the timer.</param>
  /// <returns>A task that represents the asynchronous operation.</returns>
  public async Task SetTimerActionAsync(TimerAction action)
  {
    if (_transitioning)
      return;

    var input = action switch
    {
      TimerAction.Start when State == PhaseState.Idle => Result.Success,
      TimerAction.ShortBreak when State == PhaseState.Idle => Result.Failure,
      TimerAction.LongBreak when State == PhaseState.Idle => Result.Error,
      TimerAction.Pause when Running => Result.Success,
      TimerAction.Resume when State == PhaseState.Paused => Result.Success,
      TimerAction.Stop when State != PhaseState.Idle => Result.Failure,
      _ => (Result?)null,
    };

    if (input is null)
      return;

    _transitioning = true;

    try
    {
      var remaining = Remaining;
      var next = await AdvanceAsync(Running && remaining == TimeSpan.Zero ? Result.Failure : input.Value);

      if (next == PhaseState.Paused)
        _resumePhase = State;

      _remaining = next switch
      {
        PhaseState.Idle => TimeSpan.Zero,                 // Reset remaining time when idle
        PhaseState.Paused => remaining,                   // Preserve remaining time when paused
        _ when State == PhaseState.Paused => remaining,   // Preserve remaining time when resuming from paused state
        PhaseState.Focus => TimeSpan.FromMinutes(DurationFocus),     // Set remaining time for focus phase
        PhaseState.ShortBreak => TimeSpan.FromMinutes(DurationShortBreak), // Set remaining time for short break phase
        PhaseState.LongBreak => TimeSpan.FromMinutes(DurationLongBreak), // Set remaining time for long break phase
        _ => throw new InvalidOperationException(),
      };
      _started = clock.GetTimestamp();
      State = next;
    }
    finally
    {
      _transitioning = false;
    }
  }

  public Task TickAsync() => Running && Remaining == TimeSpan.Zero
      ? SetTimerActionAsync(TimerAction.Stop)
    : Task.CompletedTask;

  // Each input runs one transition to a terminal destination, without holding a task open between clicks.
  private async Task<PhaseState> AdvanceAsync(Result input)
  {
    var step = new Transition(input);
    var machine = new StateMachine<PhaseState>(containerFactory: _ => step);
    if (State == PhaseState.Idle)
    {
      machine.RegisterState<Transition>(PhaseState.Idle, PhaseState.Focus, PhaseState.LongBreak, PhaseState.ShortBreak, parentStateId: null)
        .RegisterState<Transition>(PhaseState.Focus)
        .RegisterState<Transition>(PhaseState.ShortBreak)
        .RegisterState<Transition>(PhaseState.LongBreak);
    }
    else
    {
      var toggle = Running ? PhaseState.Paused : _resumePhase;
      machine.RegisterState<Transition>(State, onSuccess: toggle, onFailure: PhaseState.Idle)
        .RegisterState<Transition>(toggle)
        .RegisterState<Transition>(PhaseState.Idle);
    }

    await machine.RunAsync(State);
    return step.Destination;
  }

  private sealed class Transition(Result input) : IState<PhaseState>
  {
    public PhaseState Destination { get; private set; }

    public Task OnEnter(Context<PhaseState> context)
    {
      Destination = context.CurrentStateId;
      context.NextState(input);
      return Task.CompletedTask;
    }

    public Task OnEntering(Context<PhaseState> context) => Task.CompletedTask;

    public Task OnExit(Context<PhaseState> context) => Task.CompletedTask;
  }
}
