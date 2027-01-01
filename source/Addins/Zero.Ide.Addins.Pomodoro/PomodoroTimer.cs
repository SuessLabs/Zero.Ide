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
  /// <summary>Idle phase (no timer running).</summary>
  Idle,

  /// <summary>Focus phase (25 minutes).</summary>
  Focus,

  /// <summary>Short break phase (5 minutes).</summary>
  ShortBreak,

  /// <summary>Long break phase (15 minutes).</summary>
  LongBreak,

  /// <summary>Paused phase (timer is paused, can resume to previous phase).</summary>
  Paused,
}

/// <summary>Actions that control the timer's workflow, including starting a session, taking short or long breaks, pausing, resuming, and stopping.</summary>
/// <remarks>Used to indicate which operation to apply to the timer state.</remarks>
internal enum TimerAction
{
  /// <summary>Starts a focus session when the timer is idle.</summary>
  Start,

  /// <summary>Starts a short break when the timer is idle.</summary>
  ShortBreak,

  /// <summary>Starts a long break when the timer is idle.</summary>
  LongBreak,

  /// <summary>Suspends the current focus session or break and preserves its remaining time.</summary>
  Pause,

  /// <summary>Continues the paused phase from its remaining time.</summary>
  Resume,

  /// <summary>Ends the running or paused phase and resets the timer to idle.</summary>
  Stop
}

internal sealed class PomodoroTimer(TimeProvider clock)
{
  private const string PausedSymbol = "\u23F8";

  private TimeSpan _remaining;
  private PhaseState _resumePhaseState;
  private long _started;
  private bool _transitioning;

  public Durations Minutes { get; set; } = Durations.Default;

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
        _resumePhaseState = State;

      _remaining = next switch
      {
        PhaseState.Idle => TimeSpan.Zero,                 // Reset remaining time when idle
        PhaseState.Paused => remaining,                   // Preserve remaining time when paused
        _ when State == PhaseState.Paused => remaining,   // Preserve remaining time when resuming from paused state
        PhaseState.Focus => TimeSpan.FromMinutes(Minutes.Focus),            // Set remaining time for focus phase
        PhaseState.ShortBreak => TimeSpan.FromMinutes(Minutes.ShortBreak),  // Set remaining time for short break phase
        PhaseState.LongBreak => TimeSpan.FromMinutes(Minutes.LongBreak),    // Set remaining time for long break phase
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
    // Create a state machine with a single transition step that captures the input result and determines the next state.
    var step = new StateTransition(input);
    var machine = new StateMachine<PhaseState>(containerFactory: _ => step);

    if (State == PhaseState.Idle)
    {
      machine.RegisterState<StateTransition>(PhaseState.Idle, PhaseState.Focus, PhaseState.LongBreak, PhaseState.ShortBreak, parentStateId: null)
             .RegisterState<StateTransition>(PhaseState.Focus)
             .RegisterState<StateTransition>(PhaseState.ShortBreak)
             .RegisterState<StateTransition>(PhaseState.LongBreak);
    }
    else
    {
      // When paused, the next state is determined by the previous phase before pausing.
      var pausedOrNextState = Running ? PhaseState.Paused : _resumePhaseState;

      machine.RegisterState<StateTransition>(State, onSuccess: pausedOrNextState, onFailure: PhaseState.Idle)
             .RegisterState<StateTransition>(pausedOrNextState)
             .RegisterState<StateTransition>(PhaseState.Idle);
    }

    await machine.RunAsync(State);
    return step.Destination;
  }

  /// <summary>Represents a phase state that captures the entered state and immediately advances using a supplied result.</summary>
  /// <remarks>Records the current state as the destination before requesting the next state.</remarks>
  /// <param name="input">Result forwarded to the next state when the transition occurs.</param>
  private sealed class StateTransition(Result input) : IState<PhaseState>
  {
    /// <summary>Gets the destination phase state.</summary>
    public PhaseState Destination { get; private set; }

    #region State Entry Point

    public Task OnEntering(Context<PhaseState> context) => Task.CompletedTask;

    #endregion State Entry Point

    public Task OnEnter(Context<PhaseState> context)
    {
      Destination = context.CurrentStateId;
      context.NextState(input);

      return Task.CompletedTask;
    }

    public Task OnExit(Context<PhaseState> context) => Task.CompletedTask;
  }
}
