using System;
using System.Threading;

namespace Lotfi.Engine;

/// <summary>
/// Supplies workspaces to the span overload that takes no explicit workspace: allocation-free at steady state, with no
/// shared memory traffic when one thread evaluates one system, and without keeping any system alive.
/// </summary>
/// <remarks>
/// <para>
/// Each system strongly owns a small array of workspaces, created lazily. A workspace is claimed by a compare-and-swap
/// of its in-use flag and released by clearing it, so no workspace is ever used by two evaluations at once — also when
/// an evaluation re-enters a system on the same thread (a <c>Custom</c> term that evaluates a system).
/// </para>
/// <para>
/// The only static state is a per-thread hint: a <see cref="WeakReference{T}"/> (allocated once per thread and
/// re-targeted) to the workspace the thread used last. When it belongs to the system being evaluated and is free, it is
/// claimed without touching the shared array; otherwise the array is scanned from a thread-specific position, so
/// threads that alternate between systems stay allocation-free and concurrent threads rarely compete for a slot. Being
/// weak, the hint never keeps a dropped system (or its buffers) alive. When every slot is busy, a temporary workspace is
/// created for that one evaluation.
/// </para>
/// </remarks>
internal sealed class WorkspacePool
{
    [ThreadStatic]
    private static WeakReference<FuzzyWorkspace>? t_last;

    private readonly FuzzySystem _owner;
    private readonly FuzzyWorkspace?[] _slots;

    public WorkspacePool(FuzzySystem owner)
    {
        _owner = owner;
        _slots = new FuzzyWorkspace?[Math.Min(Math.Max(2 * Environment.ProcessorCount, 4), 128)];
    }

    public FuzzyWorkspace Rent()
    {
        var hint = t_last;
        if (hint is not null && hint.TryGetTarget(out var last) && ReferenceEquals(last.System, _owner) && last.TryClaim())
        {
            return last;
        }

        return RentShared(hint);
    }

    /// <summary>Releases a workspace obtained from <see cref="Rent"/>.</summary>
    public static void Return(FuzzyWorkspace workspace) => workspace.Release();

    private FuzzyWorkspace RentShared(WeakReference<FuzzyWorkspace>? hint)
    {
        var slots = _slots;
        var start = (int)((uint)Environment.CurrentManagedThreadId % (uint)slots.Length);
        for (var n = 0; n < slots.Length; n++)
        {
            var i = start + n;
            if (i >= slots.Length)
            {
                i -= slots.Length;
            }

            var workspace = Volatile.Read(ref slots[i]);
            if (workspace is null)
            {
                // A new workspace is born claimed; if another thread filled the slot first, compete for that one.
                var created = _owner.CreatePooledWorkspace();
                workspace = Interlocked.CompareExchange(ref slots[i], created, null);
                if (workspace is null)
                {
                    Remember(hint, created);
                    return created;
                }
            }

            if (workspace.TryClaim())
            {
                Remember(hint, workspace);
                return workspace;
            }
        }

        // More simultaneous (or re-entrant) evaluations than slots: a temporary workspace, dropped after use.
        return _owner.CreateWorkspace();
    }

    private static void Remember(WeakReference<FuzzyWorkspace>? hint, FuzzyWorkspace workspace)
    {
        if (hint is null)
        {
            t_last = new WeakReference<FuzzyWorkspace>(workspace);
        }
        else
        {
            hint.SetTarget(workspace);
        }
    }
}
