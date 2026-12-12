// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// SimulationParity <npc-brain.fll> [seed] [steps]: runs the Unity sample's C# simulation with the .NET library and
// prints what the Unreal demo's self-check prints for its run (unreal/LotfiDemo/Source/LotfiDemoSimulation, SelfCheck):
// every 15th step as "s <step>" and eight IEEE 754 bit patterns (NPC x, y, opponent x, y, health, threat, aggression,
// urgency), then an FNV-1a hash over the bits of every step.

using System;
using System.Globalization;
using System.IO;
using Lotfi;
using Lotfi.Samples.NpcBrain;

if (args.Length < 1)
{
    Console.Error.WriteLine("usage: SimulationParity <npc-brain.fll> [seed] [steps]");
    return 2;
}

var seed = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 3;
var steps = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 3600;
var simulation = new NpcBrainSimulation(FuzzySystem.FromFll(File.ReadAllText(args[0])), seed);
var hash = 14695981039346656037UL;
for (var step = 1; step <= steps; step++)
{
    simulation.Step();
    double[] state =
    {
        simulation.Npc.Position.X, simulation.Npc.Position.Y, simulation.Opponent.Position.X, simulation.Opponent.Position.Y,
        simulation.NpcHealth, simulation.Threat, simulation.Aggression, simulation.Urgency,
    };
    var line = "s " + step.ToString(CultureInfo.InvariantCulture);
    foreach (var value in state)
    {
        var bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        for (var b = 0; b < 8; b++)
        {
            hash ^= (bits >> (8 * b)) & 0xFF;
            hash *= 1099511628211UL;
        }

        line += " " + bits.ToString("x16", CultureInfo.InvariantCulture);
    }

    if (step % 15 == 0)
    {
        Console.WriteLine(line);
    }
}

Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"sim seed={seed} steps={steps} hash={hash:x16} downs={simulation.Downs}"));
return 0;
