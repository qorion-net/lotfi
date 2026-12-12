namespace Lotfi.Tests.Support;

/// <summary>
/// Tests that measure allocations with <see cref="GC.GetAllocatedBytesForCurrentThread"/> run in this collection, alone
/// (after the parallel tests): with dozens of other tests starting threads, loading types and allocating gigabytes
/// concurrently, a measurement window occasionally picked up a one-off ~8 KB runtime allocation that never reproduced
/// in isolation or under synthetic GC pressure.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AllocationSensitive
{
    public const string Name = "Allocation-sensitive";
}
