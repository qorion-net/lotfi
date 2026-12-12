#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Lotfi.Samples.NpcBrain;

/// <summary>The console reports: the timeline of a run, the explanation of one decision, CSV.</summary>
internal static class Timeline
{
    private const double PhaseDwell = 0.3;
    private const double ContactGap = 0.5;

    private static readonly string[] Phases = ["FLEE", "CAUTIOUS", "ATTACK"];

    /// <summary>The phase of an aggression value, as the Unity overlay names it: FLEE below 35, ATTACK above 65.</summary>
    public static int Phase(double aggression) => aggression < 35 ? 0 : aggression > 65 ? 2 : 1;

    public static string Report(Recording run)
    {
        var brain = run.Brain;
        var model = brain.Model;
        var steps = run.Snapshots;
        var text = new StringBuilder();
        text.AppendLine("Lotfi · NPC brain, headless");
        text.AppendLine($"brain       {System.IO.Path.GetFileName(brain.SourcePath)}: {model.Inputs.Count} inputs → {model.Rules.Count} rules → {model.Outputs.Count} outputs, exact centroid");
        text.AppendLine($"simulation  the Unity sample's Simulation/*.cs · seed {run.Seed} · {run.Duration:0.#} s at {1 / run.TimeStep:0} steps/s · {steps.Count} decisions");
        text.AppendLine();
        text.AppendLine("Timeline: every change of phase (FLEE < 35 ≤ CAUTIOUS ≤ 65 < ATTACK, held for 0.3 s), the inputs → outputs at that");
        text.AppendLine("step and the aggression terms that produced it (activation ← strongest rule), interleaved with what happened.");
        text.AppendLine();
        foreach (var line in Lines(run))
        {
            text.AppendLine(line);
        }

        text.AppendLine();
        text.Append(Strips(run));
        text.AppendLine();
        text.Append(Summary(run));
        return text.ToString();
    }

    /// <summary>Phase changes with the inputs and outputs, interleaved with what happened.</summary>
    private static IEnumerable<string> Lines(Recording run)
    {
        var steps = run.Snapshots;
        var dwell = (int)Math.Round(PhaseDwell / run.TimeStep);

        // Hysteresis: a phase only changes once aggression is 2 points past the threshold, so that values hovering
        // around 35 or 65 do not flap.
        var phases = new int[steps.Count];
        for (var i = 0; i < steps.Count; i++)
        {
            var a = steps[i].Aggression;
            phases[i] = i == 0 ? Phase(a) : a > 67 ? 2 : a < 33 ? 0 : a is > 37 and < 63 ? 1 : phases[i - 1];
        }

        var events = Events(run).ToList();
        var next = 0;
        var phase = -1;
        for (var i = 0; i < steps.Count; i++)
        {
            var candidate = phases[i];
            var settled = i == 0 || (i + dwell < steps.Count && Enumerable.Range(i, dwell).All(k => phases[k] == candidate));
            if (candidate == phase || !settled)
            {
                continue;
            }

            while (next < events.Count && events[next].Time <= steps[i].Time)
            {
                yield return events[next++].Text;
            }

            phase = candidate;
            foreach (var line in PhaseLines(run, steps[i], phase))
            {
                yield return line;
            }
        }

        while (next < events.Count)
        {
            yield return events[next++].Text;
        }
    }

    private static IEnumerable<string> PhaseLines(Recording run, Snapshot s, int phase)
    {
        yield return string.Create(
            CultureInfo.InvariantCulture,
            $"  {s.Time,5:0.0} s  {Phases[phase],-8}  health {s.Health,5:0.0} · distance {s.Distance,4:0.0} m · threat {s.Threat,5:0.0}  →  aggression {s.Aggression,4:0.0} · urgency {s.Urgency:0.00}");

        // Which aggression terms are active, how strongly, and the rule that set each (Maximum aggregation).
        var explanation = run.Brain.Explain(s);
        var output = explanation.Outputs[run.Brain.Aggression];
        var terms = output.Activations
            .Where(a => a.Degree > 0)
            .OrderByDescending(a => a.Degree)
            .Select(a =>
            {
                var rule = explanation.Rules
                    .Where(r => r.Rule.Consequents.Any(c => c.VariableName == output.Variable.Name && c.TermName == a.Term.Name))
                    .OrderByDescending(r => r.Activation)
                    .ThenBy(r => r.Number)
                    .First();
                return string.Create(CultureInfo.InvariantCulture, $"{a.Term.Name} {a.Degree:0.00} ← #{rule.Number} {Condition(rule.Rule)}");
            });
        yield return "                     " + string.Join(";  ", terms);
    }
    /// <summary>What happened: chases, blows exchanged (summarised per contact), downs.</summary>
    private static IEnumerable<(double Time, string Text)> Events(Recording run)
    {
        var steps = run.Snapshots;
        var gap = (int)Math.Round(ContactGap / run.TimeStep);
        var list = new List<(double, string)>();
        for (var i = 1; i < steps.Count; i++)
        {
            var s = steps[i];
            if ((s.Events & SimulationEvents.ChaseStarted) != 0)
            {
                list.Add((s.Time, $"  {s.Time,5:0.0} s  · the opponent spots the NPC {s.Distance:0.0} m away and gives chase"));
            }

            if ((s.Events & SimulationEvents.ChaseAbandoned) != 0)
            {
                list.Add((s.Time, $"  {s.Time,5:0.0} s  · the opponent gives up the chase and rests"));
            }

            if (s.OpponentState == OpponentState.Patrol && steps[i - 1].OpponentState == OpponentState.Rest)
            {
                list.Add((s.Time, $"  {s.Time,5:0.0} s  · the opponent patrols again"));
            }

            if ((s.Events & SimulationEvents.NpcDowned) != 0)
            {
                list.Add((s.Time, $"  {s.Time,5:0.0} s  · the NPC is downed (health 0)"));
            }
        }

        // Blows: a contact is a run of steps in which either side lands a hit, with gaps shorter than 0.5 s.
        var startIndex = -1;
        var lastIndex = -1;
        for (var i = 0; i <= steps.Count; i++)
        {
            var hit = i < steps.Count && (steps[i].Events & (SimulationEvents.NpcHurt | SimulationEvents.NpcStruck)) != 0;
            if (hit)
            {
                if (startIndex < 0)
                {
                    startIndex = i;
                }

                lastIndex = i;
                continue;
            }

            if (startIndex >= 0 && (i == steps.Count || i - lastIndex > gap))
            {
                list.Add((steps[startIndex].Time, Contact(run, startIndex, lastIndex)));
                startIndex = -1;
            }
        }

        return list.OrderBy(e => e.Item1);
    }

    private static string Contact(Recording run, int first, int last)
    {
        var steps = run.Snapshots;
        double hurt = 0, struck = 0, weakest = double.PositiveInfinity;
        for (var i = first; i <= last; i++)
        {
            hurt += (steps[i].Events & SimulationEvents.NpcHurt) != 0 ? run.TimeStep : 0;
            struck += (steps[i].Events & SimulationEvents.NpcStruck) != 0 ? run.TimeStep : 0;
            weakest = Math.Min(weakest, steps[i].Threat);
        }

        var before = steps[Math.Max(0, first - 1)];
        var after = steps[last];
        var time = string.Create(CultureInfo.InvariantCulture, $"  {steps[first].Time,5:0.0} s  · blows until {after.Time:0.0} s: ");
        return struck > 0
            ? time + string.Create(CultureInfo.InvariantCulture, $"the NPC strikes for {struck:0.0} s and is hit for {hurt:0.0} s; health {before.Health:0} → {after.Health:0}, opponent strength {before.Threat:0} → {weakest:0}")
            : time + string.Create(CultureInfo.InvariantCulture, $"the NPC is hit for {hurt:0.0} s without striking back; health {before.Health:0} → {after.Health:0}");
    }
    /// <summary>Strip charts of aggression, health and the opponent's state.</summary>
    private static string Strips(Recording run)
    {
        const string levels = " ▁▂▃▄▅▆▇█";
        var steps = run.Snapshots;
        var columns = Math.Clamp((int)Math.Round(run.Duration / 0.5), 10, 72);
        var perColumn = run.Duration / columns;
        var aggression = new StringBuilder();
        var health = new StringBuilder();
        var opponent = new StringBuilder();
        var phases = new StringBuilder();
        for (var c = 0; c < columns; c++)
        {
            var from = (int)Math.Round(c * perColumn / run.TimeStep);
            var to = Math.Min(steps.Count - 1, (int)Math.Round((c + 1) * perColumn / run.TimeStep));
            var window = Enumerable.Range(from, Math.Max(1, to - from)).Select(i => steps[i]).ToArray();
            var a = window.Average(s => s.Aggression);
            aggression.Append(levels[(int)Math.Round(a / 100 * (levels.Length - 1))]);
            phases.Append("fca"[Phase(a)]);
            health.Append(levels[(int)Math.Round(window.Average(s => s.Health) / 100 * (levels.Length - 1))]);
            var state = window.GroupBy(s => s.OpponentState).OrderByDescending(g => g.Count()).First().Key;
            opponent.Append(state switch { OpponentState.Chase => 'C', OpponentState.Rest => 'r', _ => '·' });
        }

        var axis = new StringBuilder(new string(' ', columns));
        var ticks = new StringBuilder(new string(' ', columns + 6));
        var every = run.Duration <= 60 ? 10 : run.Duration <= 180 ? 30 : 60;
        for (var t = 0; t <= run.Duration + 1e-9; t += every)
        {
            var column = Math.Min(columns - 1, (int)Math.Round(t / perColumn));
            axis[column] = '|';
            var label = t.ToString(CultureInfo.InvariantCulture) + "s";
            for (var k = 0; k < label.Length && column + k < ticks.Length; k++)
            {
                ticks[column + k] = label[k];
            }
        }

        var text = new StringBuilder();
        text.AppendLine($"  time        {axis}");
        text.AppendLine($"              {ticks.ToString().TrimEnd()}");
        text.AppendLine($"  aggression  {aggression}");
        text.AppendLine($"  phase       {phases}");
        text.AppendLine($"  health      {health}");
        text.AppendLine($"  opponent    {opponent}");
        text.AppendLine("              aggression and health: ▁ low … █ high · phase: f flee, c cautious, a attack");
        text.AppendLine("              opponent: C chasing, r resting, · patrolling");
        return text.ToString();
    }

    private static string Summary(Recording run)
    {
        var steps = run.Snapshots;
        var dt = run.TimeStep;
        var share = new double[3];
        foreach (var s in steps)
        {
            share[Phase(s.Aggression)] += 1.0 / steps.Count;
        }

        var hurt = steps.Count(s => (s.Events & SimulationEvents.NpcHurt) != 0) * dt;
        var struck = steps.Count(s => (s.Events & SimulationEvents.NpcStruck) != 0) * dt;
        var chases = steps.Count(s => (s.Events & SimulationEvents.ChaseStarted) != 0);
        var abandoned = steps.Count(s => (s.Events & SimulationEvents.ChaseAbandoned) != 0);
        var lowest = steps.MinBy(s => s.Health);
        var calm = steps.MinBy(s => s.Aggression);
        var fierce = steps.MaxBy(s => s.Aggression);
        var text = new StringBuilder();
        text.AppendLine($"Summary of {run.Duration:0.#} s");
        text.AppendLine($"  phases      attack {share[2]:P0} · cautious {share[1]:P0} · flee {share[0]:P0} of the time");
        text.AppendLine($"  aggression  {calm.Aggression:0.0} (t = {calm.Time:0.0} s) to {fierce.Aggression:0.0} (t = {fierce.Time:0.0} s); urgency {steps.Min(s => s.Urgency):0.00}–{steps.Max(s => s.Urgency):0.00}");
        text.AppendLine($"  fighting    the NPC struck for {struck:0.0} s and was hit for {hurt:0.0} s; lowest health {lowest.Health:0.0} at t = {lowest.Time:0.0} s; {(steps[^1].Downs == 0 ? "never downed" : $"downed {steps[^1].Downs} time(s)")}");
        text.AppendLine($"  opponent    started {chases} chase(s), gave up {abandoned}");
        text.AppendLine($"  next        --explain <t> shows every term degree and rule activation behind one decision");
        return text.ToString().Replace(" %", "%", StringComparison.Ordinal);
    }

    /// <summary>The full explanation of the decision at a moment of the run.</summary>
    public static string Explain(Recording run, double time)
    {
        var s = run.At(time);
        var explanation = run.Brain.Explain(s);
        var state = s.OpponentState switch { OpponentState.Chase => "chasing", OpponentState.Rest => "resting", _ => "patrolling" };
        var text = new StringBuilder();
        text.AppendLine($"Lotfi · NPC brain at t = {s.Time:0.000} s (seed {run.Seed}, step {s.Step})");
        text.AppendLine($"arena     NPC at {s.Npc} with health {s.Health:0.###}; opponent at {s.Opponent}, {state}, strength {s.Threat:0.###}; {s.Distance:0.###} m apart");
        text.AppendLine($"decision  aggression {s.Aggression:0.###} ({Phases[Phase(s.Aggression)]}) · urgency {s.Urgency:0.###}");
        text.AppendLine();
        text.AppendLine(explanation.ToString());
        var aggregated = explanation.Outputs[run.Brain.Aggression].AggregatedSet;
        if (aggregated is not null)
        {
            text.AppendLine();
            text.AppendLine($"aggression's aggregated set {aggregated}");
            text.AppendLine($"its centroid, computed exactly from those breakpoints: {aggregated.Centroid():0.######}");
        }

        text.AppendLine();
        text.AppendLine("Explain recomputes the decision the simulation made at this step and reproduces it exactly.");
        return text.ToString();
    }

    /// <summary>Every step as CSV.</summary>
    public static string Csv(Recording run)
    {
        var text = new StringBuilder("step,time,health,distance,threat,aggression,urgency,opponent_state,events,npc_x,npc_y,opponent_x,opponent_y,downs\n");
        foreach (var s in run.Snapshots)
        {
            text.Append(CultureInfo.InvariantCulture, $"{s.Step},{s.Time:0.######},{s.Health:R},{s.Distance:R},{s.Threat:R},{s.Aggression:R},{s.Urgency:R},{s.OpponentState},{(int)s.Events},{s.Npc.X:R},{s.Npc.Y:R},{s.Opponent.X:R},{s.Opponent.Y:R},{s.Downs}\n");
        }

        return text.ToString();
    }

    /// <summary>A rule's antecedent as short text: the first variable's name is left out ("healthy · threat not strong").</summary>
    private static string Condition(Rule rule)
    {
        var text = rule.Text;
        var start = text.StartsWith("if ", StringComparison.Ordinal) ? 3 : 0;
        var end = text.IndexOf(" then ", StringComparison.Ordinal);
        var parts = text[start..(end < 0 ? text.Length : end)].Split(" and ");
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = parts[i].Replace(" is ", " ", StringComparison.Ordinal);
        }

        var first = parts[0].IndexOf(' ', StringComparison.Ordinal);
        parts[0] = first < 0 ? parts[0] : parts[0][(first + 1)..];
        return string.Join(" · ", parts);
    }
}
