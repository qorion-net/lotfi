using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>An immutable list of named items that can also be looked up by name (ordinal, case-sensitive).</summary>
/// <typeparam name="T">The item type.</typeparam>
public abstract class NamedCollection<T> : IReadOnlyList<T>
    where T : class
{
    private readonly T[] _items;
    private readonly string[] _names;
    private readonly Dictionary<string, int> _indexByName;
    private readonly string _description;

    private protected NamedCollection(T[] items, Func<T, string> nameOf, string description)
    {
        _items = items;
        _description = description;
        _names = new string[items.Length];
        _indexByName = new Dictionary<string, int>(items.Length, StringComparer.Ordinal);
        for (var i = 0; i < items.Length; i++)
        {
            _names[i] = nameOf(items[i]);
            _indexByName[_names[i]] = i;
        }

        Names = Array.AsReadOnly(_names);
    }

    /// <summary>The number of items.</summary>
    public int Count => _items.Length;

    /// <summary>The names of the items, in order.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>The item at <paramref name="index"/>.</summary>
    /// <param name="index">A zero-based index.</param>
    /// <returns>The item.</returns>
    public T this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_items.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, $"The index must be in [0, {_items.Length - 1}].");
            }

            return _items[index];
        }
    }

    /// <summary>The item named <paramref name="name"/>.</summary>
    /// <param name="name">The item name.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentException">No item has that name (the message suggests the closest one).</exception>
    public T this[string name]
    {
        get
        {
            var index = IndexOf(name);
            if (index < 0)
            {
                throw new ArgumentException($"There is no {_description} named '{name}'.{Suggestions.Sentence(Suggestions.Closest(name ?? string.Empty, _names))}", nameof(name));
            }

            return _items[index];
        }
    }

    /// <summary>Finds an item by name.</summary>
    /// <param name="name">The item name.</param>
    /// <param name="item">The item, when found.</param>
    /// <returns><c>true</c> when an item has that name.</returns>
    public bool TryGet(string name, [NotNullWhen(true)] out T? item)
    {
        var index = IndexOf(name);
        item = index < 0 ? null : _items[index];
        return item is not null;
    }

    /// <summary>The index of the item named <paramref name="name"/>.</summary>
    /// <param name="name">The item name.</param>
    /// <returns>The zero-based index, or −1 when absent.</returns>
    public int IndexOf(string name) => name is not null && _indexByName.TryGetValue(name, out var index) ? index : -1;

    /// <summary>Whether an item has the given name.</summary>
    /// <param name="name">The item name.</param>
    /// <returns><c>true</c> when present.</returns>
    public bool Contains(string name) => IndexOf(name) >= 0;

    /// <summary>Enumerates the items in order.</summary>
    /// <returns>The enumerator.</returns>
    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>The input or output variables of a <see cref="FuzzySystem"/>, by position and by name.</summary>
/// <typeparam name="T"><see cref="InputVariable"/> or <see cref="OutputVariable"/>.</typeparam>
public sealed class VariableCollection<T> : NamedCollection<T>
    where T : Variable
{
    internal VariableCollection(T[] items, string description)
        : base(items, v => v.Name, description)
    {
    }
}

/// <summary>The terms of a <see cref="Variable"/>, by position and by name.</summary>
public sealed class TermCollection : NamedCollection<Term>
{
    internal TermCollection(Term[] items, string variableName)
        : base(items, t => t.Name, $"term of variable '{variableName}'")
    {
    }
}
