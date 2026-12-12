namespace Lotfi.Unity.Editor.Tests.ModelEditor
{
    /// <summary>Small models for the model editor's tests, next to the package's <c>TestModels</c>.</summary>
    internal static class EditorTestModels
    {
        /// <summary>A Tsukamoto model: monotonic output terms with a weighted average.</summary>
        public const string TsukamotoFll =
            "Engine: valve\n" +
            "InputVariable: pressure\n" +
            "  range: 0 10\n" +
            "  term: low ZShape 2 6\n" +
            "  term: high SShape 4 8\n" +
            "OutputVariable: valve\n" +
            "  range: 0 100\n" +
            "  defuzzifier: WeightedAverage\n" +
            "  term: shut ZShape 5 45\n" +
            "  term: open Ramp 20 80\n" +
            "RuleBlock:\n" +
            "  conjunction: Minimum\n" +
            "  rule: if pressure is high then valve is shut\n" +
            "  rule: if pressure is low then valve is open with 0.8\n";

        /// <summary>A Sugeno model with two inputs and Linear consequents (coefficients are positional, one per input).</summary>
        public const string SugenoLinearFll =
            "Engine: planes\n" +
            "InputVariable: x1\n" +
            "  range: 0 10\n" +
            "  term: small Trapezoid 0 0 2 4\n" +
            "  term: large Trapezoid 6 8 10 10\n" +
            "InputVariable: x2\n" +
            "  range: -5 5\n" +
            "  term: neg Trapezoid -5 -5 -1 1\n" +
            "  term: pos Trapezoid -1 1 5 5\n" +
            "OutputVariable: y\n" +
            "  range: -100 100\n" +
            "  defuzzifier: WeightedAverage\n" +
            "  term: a Linear 2 -1.5 5\n" +
            "  term: b Linear 0.5 3 -10\n" +
            "  term: c Constant 7\n" +
            "RuleBlock:\n" +
            "  conjunction: AlgebraicProduct\n" +
            "  disjunction: AlgebraicSum\n" +
            "  rule: if x1 is small and x2 is neg then y is a\n" +
            "  rule: if x1 is small and x2 is pos then y is b\n" +
            "  rule: if x1 is large or x2 is pos then y is c with 0.4\n";

        /// <summary>
        /// Every feature the editor must carry through unchanged: hedges, parentheses, weights, several consequents,
        /// per-output aggregation and defuzzifiers, Lotfi directives, shoulders at infinity, heights, Discrete terms,
        /// NaN defaults, every out-of-range policy and Unicode names.
        /// </summary>
        public const string FeaturesFll =
            "Engine: features\n" +
            "InputVariable: obsługa\n" +
            "  range: 0 10\n" +
            "  lock-range: true\n" +
            "  term: kiepska Triangle -inf 0 5\n" +
            "  term: dobra Gaussian 5 1.5 0.8\n" +
            "  term: wyśmienita Triangle 5 10 inf\n" +
            "InputVariable: speed\n" +
            "  range: -1 1\n" +
            "  lock-range: false\n" +
            "  # lotfi: out-of-range Throw\n" +
            "  term: slow Discrete -1 1 0 0.25 1 0\n" +
            "  term: fast Bell 1 0.5 2\n" +
            "  term: speedy Rectangle 0.2 0.9 0.5\n" +
            "InputVariable: free\n" +
            "  range: 0 1\n" +
            "  lock-range: false\n" +
            "  term: on Binary 0.5 inf\n" +
            "OutputVariable: tip\n" +
            "  range: 0 30\n" +
            "  lock-range: true\n" +
            "  aggregation: Maximum\n" +
            "  # lotfi: integration Auto\n" +
            "  defuzzifier: Centroid 100\n" +
            "  default: nan\n" +
            "  term: cheap Triangle 0 5 10\n" +
            "  term: average Trapezoid 8 12 18 22\n" +
            "  term: generous Gaussian 25 3\n" +
            "OutputVariable: urgency\n" +
            "  range: 0 1\n" +
            "  aggregation: BoundedSum\n" +
            "  # lotfi: integration Riemann 101\n" +
            "  defuzzifier: Bisector 101\n" +
            "  default: 0.25\n" +
            "  term: calm Ramp 1 0\n" +
            "  term: alert Ramp 0 1\n" +
            "OutputVariable: shout\n" +
            "  range: 0 1\n" +
            "  aggregation: Maximum\n" +
            "  defuzzifier: LargestOfMaximum 200\n" +
            "  default: 0\n" +
            "  term: quiet Rectangle 0 0.4\n" +
            "  term: loud Rectangle 0.4 1\n" +
            "RuleBlock: rules\n" +
            "  conjunction: Minimum\n" +
            "  disjunction: Maximum\n" +
            "  implication: AlgebraicProduct\n" +
            "  rule: if obsługa is kiepska or (speed is not very slow and free is on) then tip is cheap\n" +
            "  rule: if obsługa is somewhat dobra then tip is average and urgency is calm with 0.75\n" +
            "  rule: if obsługa is extremely wyśmienita and speed is seldom fast then tip is generous and shout is loud\n" +
            "  rule: if speed is speedy then urgency is alert and shout is quiet with 0\n";
    }
}
