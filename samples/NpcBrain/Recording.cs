#nullable enable

using System;
using System.Collections.Generic;
using System.IO;

namespace Lotfi.Samples.NpcBrain;

/// <summary>The brain file and the positions of its variables.</summary>
internal sealed class Brain
{
    private Brain(FuzzySystem system, string path)
    {
        Model = system;
        SourcePath = path;
        Health = Require(system.Inputs.IndexOf(FuzzyDecisionMaker.HealthInput));
        Distance = Require(system.Inputs.IndexOf(FuzzyDecisionMaker.DistanceInput));
        Threat = Require(system.Inputs.IndexOf(FuzzyDecisionMaker.ThreatInput));
        Aggression = Require(system.Outputs.IndexOf(FuzzyDecisionMaker.AggressionOutput));
        Urgency = Require(system.Outputs.IndexOf(FuzzyDecisionMaker.UrgencyOutput));
    }

    /// <summary>The compiled brain.</summary>
    public FuzzySystem Model { get; }

    /// <summary>The file it was loaded from.</summary>
    public string SourcePath { get; }

    public int Health { get; }

    public int Distance { get; }

    public int Threat { get; }

    public int Aggression { get; }

    public int Urgency { get; }

    /// <summary>Loads <c>npc-brain.fll</c>, which the project links from the Unity sample and copies next to the program.</summary>
    /// <param name="path">Another brain file, or <c>null</c> for the sample's.</param>
    /// <returns>The brain.</returns>
    public static Brain Load(string? path = null)
    {
        path ??= Path.Combine(AppContext.BaseDirectory, "npc-brain.fll");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"The brain file '{path}' does not exist.", path);
        }

        return new Brain(FuzzySystem.Load(path), path);
    }

    /// <summary>The input vector (in the brain's declared order) that the simulation passed at a snapshot.</summary>
    /// <param name="snapshot">The snapshot.</param>
    /// <returns>The inputs.</returns>
    public double[] Inputs(in Snapshot snapshot)
    {
        var inputs = new double[Model.Inputs.Count];
        for (var i = 0; i < inputs.Length; i++)
        {
            inputs[i] = 0.5 * (Model.Inputs[i].Min + Model.Inputs[i].Max);
        }

        inputs[Health] = snapshot.Health;
        inputs[Distance] = snapshot.Distance;
        inputs[Threat] = snapshot.Threat;
        return inputs;
    }

    /// <summary>Replays the decision of a snapshot with <see cref="FuzzySystem.Explain(ReadOnlySpan{double})"/>.</summary>
    /// <param name="snapshot">The snapshot.</param>
    /// <returns>The explanation; its outputs are the snapshot's decision.</returns>
    /// <exception cref="InvalidOperationException">The explanation disagrees with the decision the simulation used.</exception>
    public Explanation Explain(in Snapshot snapshot)
    {
        var explanation = Model.Explain(Inputs(snapshot));
        var aggression = explanation.Result[Aggression];
        var urgency = explanation.Result[Urgency];
        if (!Same(aggression, snapshot.Aggression) || !Same(urgency, snapshot.Urgency))
        {
            throw new InvalidOperationException(
                $"Explain gives aggression {aggression:R} and urgency {urgency:R} at t = {snapshot.Time:0.###} s, but the simulation decided {snapshot.Aggression:R} and {snapshot.Urgency:R}.");
        }

        return explanation;
    }

    // The simulation clamps the outputs to their ranges (a no-op for this brain); Explain and Evaluate share one pipeline.
    private static bool Same(double a, double b) => a.Equals(b) || Math.Abs(a - b) <= 1e-12 * Math.Max(1.0, Math.Abs(b));

    private static int Require(int index) =>
        index >= 0 ? index : throw new ArgumentException("The brain needs the inputs health, distance, threat and the outputs aggression, urgency.");
}

/// <summary>The state of the arena after one simulation step, and the decision the brain made from it.</summary>
/// <param name="Step">The step number (0 = the initial state).</param>
/// <param name="Time">The simulated time in seconds.</param>
/// <param name="Npc">The NPC's position (metres, x right, y forward).</param>
/// <param name="NpcFacing">The NPC's facing (unit vector).</param>
/// <param name="Opponent">The opponent's position.</param>
/// <param name="OpponentFacing">The opponent's facing.</param>
/// <param name="Health">The brain's <c>health</c> input.</param>
/// <param name="Distance">The brain's <c>distance</c> input.</param>
/// <param name="Threat">The brain's <c>threat</c> input.</param>
/// <param name="Aggression">The brain's <c>aggression</c> output.</param>
/// <param name="Urgency">The brain's <c>urgency</c> output.</param>
/// <param name="OpponentState">What the opponent is doing.</param>
/// <param name="Events">What happened during the step.</param>
/// <param name="Downs">How often the NPC's health has reached zero so far.</param>
internal readonly record struct Snapshot(
    long Step,
    double Time,
    SimVector Npc,
    SimVector NpcFacing,
    SimVector Opponent,
    SimVector OpponentFacing,
    double Health,
    double Distance,
    double Threat,
    double Aggression,
    double Urgency,
    OpponentState OpponentState,
    SimulationEvents Events,
    int Downs);

/// <summary>
/// The NPC's decision maker, observed: forwards every call to the sample's <see cref="FuzzyDecisionMaker"/> and
/// remembers it, so the recording holds the exact inputs the brain received and the exact outputs it returned.
/// </summary>
internal sealed class ObservedDecisionMaker : INpcDecisionMaker
{
    private readonly FuzzyDecisionMaker _inner;

    public ObservedDecisionMaker(FuzzySystem brain)
    {
        _inner = new FuzzyDecisionMaker(brain);
    }

    public long Calls { get; private set; }

    public double Health { get; private set; }

    public double Distance { get; private set; }

    public double Threat { get; private set; }

    public double Aggression { get; private set; }

    public double Urgency { get; private set; }

    public void Decide(double health, double distance, double threat, out double aggression, out double urgency)
    {
        _inner.Decide(health, distance, threat, out aggression, out urgency);
        Health = health;
        Distance = distance;
        Threat = threat;
        Aggression = aggression;
        Urgency = urgency;
        Calls++;
    }
}

/// <summary>A recorded run: one snapshot per simulation step.</summary>
internal sealed class Recording
{
    private Recording(Brain brain, int seed, NpcBrainSettings settings, Snapshot[] snapshots)
    {
        Brain = brain;
        Seed = seed;
        Settings = settings;
        Snapshots = snapshots;
    }

    public Brain Brain { get; }

    public int Seed { get; }

    public NpcBrainSettings Settings { get; }

    /// <summary>Snapshot <c>i</c> is the state after step <c>i</c> (0 = before the first step).</summary>
    public IReadOnlyList<Snapshot> Snapshots { get; }

    public double TimeStep => Settings.TimeStep;

    public double Duration => Snapshots[^1].Time;

    /// <summary>Runs the Unity sample's simulation headlessly and records every step.</summary>
    /// <param name="brain">The brain.</param>
    /// <param name="seed">The seed (the Unity demo defaults to 3).</param>
    /// <param name="seconds">How long to simulate.</param>
    /// <returns>The recording.</returns>
    public static Recording Run(Brain brain, int seed, double seconds)
    {
        var settings = new NpcBrainSettings();
        var decisions = new ObservedDecisionMaker(brain.Model);
        var simulation = new NpcBrainSimulation(decisions, seed, settings);
        var steps = (int)Math.Ceiling((seconds / settings.TimeStep) - 1e-9);
        var snapshots = new Snapshot[steps + 1];
        snapshots[0] = Capture(simulation, decisions);
        for (var i = 1; i <= steps; i++)
        {
            simulation.Step();
            snapshots[i] = Capture(simulation, decisions);
        }

        return new Recording(brain, seed, settings, snapshots);
    }

    /// <summary>The snapshot closest to a time.</summary>
    /// <param name="time">The time in seconds.</param>
    /// <returns>The snapshot.</returns>
    public Snapshot At(double time)
    {
        var index = (int)Math.Round(time / TimeStep);
        return Snapshots[Math.Clamp(index, 0, Snapshots.Count - 1)];
    }

    private static Snapshot Capture(NpcBrainSimulation simulation, ObservedDecisionMaker decisions)
    {
        // The simulation asks the brain at the end of every step, with exactly the state it exposes afterwards.
        if (decisions.Calls != simulation.StepCount + 1
            || !decisions.Health.Equals(simulation.NpcHealth)
            || !decisions.Distance.Equals(simulation.Distance)
            || !decisions.Threat.Equals(simulation.Threat))
        {
            throw new InvalidOperationException("The simulation did not consult the brain with its current state.");
        }

        return new Snapshot(
            simulation.StepCount,
            simulation.Time,
            simulation.Npc.Position,
            simulation.Npc.Facing,
            simulation.Opponent.Position,
            simulation.Opponent.Facing,
            decisions.Health,
            decisions.Distance,
            decisions.Threat,
            simulation.Aggression,
            simulation.Urgency,
            simulation.OpponentState,
            simulation.Events,
            simulation.Downs);
    }
}
