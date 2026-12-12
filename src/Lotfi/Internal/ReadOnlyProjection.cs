using System;
using System.Collections;
using System.Collections.Generic;

namespace Lotfi.Internal;

/// <summary>
/// A live, read-only view of a list through a projection (no copy, nothing to cast back to a mutable collection).
/// </summary>
internal sealed class ReadOnlyProjection<TSource, TResult>(IReadOnlyList<TSource> source, Func<TSource, TResult> project) : IReadOnlyList<TResult>
{
    public int Count => source.Count;

    public TResult this[int index] => project(source[index]);

    public IEnumerator<TResult> GetEnumerator()
    {
        for (var i = 0; i < source.Count; i++)
        {
            yield return project(source[i]);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
