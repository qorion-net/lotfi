namespace Lotfi.Samples.NpcBrain
{
    /// <summary>
    /// A small deterministic random number generator (SplitMix64), so that a seed reproduces the same run on every
    /// runtime (Mono, IL2CPP, .NET).
    /// </summary>
    public sealed class SimRandom
    {
        private ulong _state;

        /// <summary>Creates a generator.</summary>
        /// <param name="seed">Any value; equal seeds produce equal sequences.</param>
        public SimRandom(int seed)
        {
            _state = unchecked(((ulong)(uint)seed * 0x9E3779B97F4A7C15UL) ^ 0xD1B54A32D192ED03UL);
        }

        /// <summary>The next 64 random bits.</summary>
        /// <returns>A uniformly distributed value.</returns>
        public ulong NextUInt64()
        {
            unchecked
            {
                _state += 0x9E3779B97F4A7C15UL;
                var z = _state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>A uniformly distributed value in [0, 1).</summary>
        /// <returns>The value.</returns>
        public double NextDouble() => (NextUInt64() >> 11) * (1.0 / 9007199254740992.0);

        /// <summary>A uniformly distributed value in [<paramref name="min"/>, <paramref name="max"/>).</summary>
        /// <param name="min">The inclusive lower bound.</param>
        /// <param name="max">The exclusive upper bound.</param>
        /// <returns>The value.</returns>
        public double Range(double min, double max) => min + ((max - min) * NextDouble());
    }
}
