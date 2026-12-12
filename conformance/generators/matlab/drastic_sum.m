function y = drastic_sum(a, b)
% Drastic sum: max(a, b) when min(a, b) = 0, otherwise 1.
%
% Written for generators/matlab_gen.py: MATLAB has no built-in operator of this name, which the Octave
% fuzzy-logic-toolkit models in conformance/models use. With two arguments it is the elementwise FuzzyLite
% definition (the formula Lotfi uses); with one argument it reduces the rows (dimension 1) from first to last, as
% MATLAB applies an AND/OR method to a rule's column of antecedent degrees and an aggregation method to the
% rule-by-sample matrix.
if nargin == 2
    y = pair(a, b);
    return;
end
y = a(1, :);
for k = 2:size(a, 1)
    y = pair(y, a(k, :));
end
end

function z = pair(a, b)
z = max(a, b);
z(min(a, b) ~= 0) = 1;
end
