using System.Threading;
using Lotfi.Engine;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>
/// Scratch buffers for evaluating one <see cref="FuzzySystem"/> without allocating. Create one per thread with
/// <see cref="FuzzySystem.CreateWorkspace"/> and pass it to
/// <see cref="FuzzySystem.Evaluate(System.ReadOnlySpan{double}, System.Span{double}, FuzzyWorkspace)"/>.
/// </summary>
/// <remarks>A workspace is not thread-safe: use it from one thread at a time. The system itself is thread-safe.</remarks>
public sealed class FuzzyWorkspace
{
    /// <summary>1 while a pooled workspace is claimed by an evaluation (see <see cref="WorkspacePool"/>), else 0.</summary>
    private int _inUse;

    internal FuzzyWorkspace(FuzzySystem system, WorkspaceLayout layout, bool claimed = false)
    {
        _inUse = claimed ? 1 : 0;
        System = system;
        Inputs = new double[layout.Inputs];
        Memberships = new double[layout.Slots];
        Activations = new double[layout.Rules];
        TermActivations = new double[layout.MaxTerms];
        Samples = new double[layout.MaxSamples];
        SetA = new PwlBuffer(layout.SetCapacity);
        SetB = new PwlBuffer(layout.SetCapacity);
        SetC = new PwlBuffer(layout.SetCapacity);
    }

    /// <summary>The system this workspace belongs to.</summary>
    public FuzzySystem System { get; }

    internal double[] Inputs { get; }

    internal double[] Memberships { get; }

    internal double[] Activations { get; }

    internal double[] TermActivations { get; }

    internal double[] Samples { get; }

    internal PwlBuffer SetA { get; }

    internal PwlBuffer SetB { get; }

    internal PwlBuffer SetC { get; }

    /// <summary>The aggregated set of the most recent exact Mamdani output (one of the three set buffers).</summary>
    internal PwlBuffer? LastSet { get; set; }

    /// <summary>Claims a pooled workspace for one evaluation; <c>false</c> when it is in use.</summary>
    internal bool TryClaim() => Interlocked.CompareExchange(ref _inUse, 1, 0) == 0;

    /// <summary>Releases a claimed workspace.</summary>
    internal void Release() => Volatile.Write(ref _inUse, 0);
}

/// <summary>Buffer sizes a workspace needs for a particular system.</summary>
internal readonly record struct WorkspaceLayout(int Inputs, int Slots, int Rules, int MaxTerms, int MaxSamples, int SetCapacity);
