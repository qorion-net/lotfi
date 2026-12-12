function matlab_build(conf, io)
% Build fuzzy systems in MATLAB code and write them with writeFIS into <conf>/models/written-by-matlab/, for
% generators/matlab_gen.py (run it through that script). The systems are original definitions for the conformance
% suites; together they use every built-in membership function, the built-in operators, weights that writeFIS
% shortens, negation, don't-care entries, AND and OR rules, several outputs, and offset or negative ranges.
%
% writeFIS stores numbers with 15 significant digits, so a written system can differ from the one in memory.
% <io>/build.txt receives, per file, the largest |evalfis(in memory) - evalfis(readfis(file))| over a grid of inputs.

folder = fullfile(conf, 'models', 'written-by-matlab');
if ~exist(folder, 'dir')
    mkdir(folder);
end

systems = {
    'mw_mamdani', plant(mamfis('Name', 'plant', 'AndMethod', 'prod', 'OrMethod', 'probor', ...
        'ImplicationMethod', 'prod', 'AggregationMethod', 'sum', 'DefuzzificationMethod', 'centroid'))
    'mw_bisector', plant(mamfis('Name', 'plant', 'DefuzzificationMethod', 'bisector'))
    'mw_lom', plant(mamfis('Name', 'plant', 'AggregationMethod', 'probor', 'DefuzzificationMethod', 'lom'))
    'mw_sugeno', vehicle(sugfis('Name', 'vehicle', 'AndMethod', 'min', 'OrMethod', 'max', 'DefuzzificationMethod', 'wtaver'))
    'mw_sugeno_wtsum', vehicle(sugfis('Name', 'vehicle', 'DefuzzificationMethod', 'wtsum'))
    };

report = fopen(fullfile(io, 'build.txt'), 'w');
options = evalfisOptions('OutOfRangeInputValueMessage', 'none', 'NoRuleFiredMessage', 'none', 'EmptyOutputFuzzySetMessage', 'none');
for k = 1:size(systems, 1)
    file = fullfile(folder, [systems{k, 1} '.fis']);
    writeFIS(systems{k, 2}, file);
    read = readfis(file);
    grid = inputGrid(systems{k, 2}, 9);
    worst = 0;
    for i = 1:size(grid, 1)
        worst = max(worst, max(abs(evalfis(systems{k, 2}, grid(i, :), options) - evalfis(read, grid(i, :), options))));
    end
    fprintf(report, '%s\t%.17g\t%d\n', systems{k, 1}, worst, size(grid, 1));
end
fclose(report);
end

function fis = plant(fis)
% Two inputs, two outputs; parameters such as 1/3, pi/10 and sqrt(2)/10 have no short decimal form.
fis = addInput(fis, [0 1], 'Name', 'pressure');
fis = addMF(fis, 'pressure', 'zmf', [0.1 0.45], 'Name', 'low');
fis = addMF(fis, 'pressure', 'gaussmf', [sqrt(2)/10 0.5], 'Name', 'nominal');
fis = addMF(fis, 'pressure', 'linsmf', [0.55 0.95], 'Name', 'high');
fis = addInput(fis, [-3 7], 'Name', 'flow');
fis = addMF(fis, 'flow', 'trapmf', [-3 -3 -1 0.5], 'Name', 'reverse');
fis = addMF(fis, 'flow', 'gbellmf', [1.5 2.5 2], 'Name', 'steady');
fis = addMF(fis, 'flow', 'pimf', [3 5 2*pi 7.5], 'Name', 'surge');
fis = addMF(fis, 'flow', 'dsigmf', [4 -1 4 1/3], 'Name', 'dip');
fis = addOutput(fis, [0 100], 'Name', 'valve');
fis = addMF(fis, 'valve', 'trimf', [0 0 100/3], 'Name', 'shut');
fis = addMF(fis, 'valve', 'gauss2mf', [8 40 12 60], 'Name', 'part');
fis = addMF(fis, 'valve', 'linsmf', [55 100], 'Name', 'wide');
fis = addMF(fis, 'valve', 'psigmf', [0.5 20 -0.5 45], 'Name', 'cracked');
fis = addOutput(fis, [-1 1], 'Name', 'alarm');
fis = addMF(fis, 'alarm', 'linzmf', [-0.8 0], 'Name', 'quiet');
fis = addMF(fis, 'alarm', 'smf', [-0.2 0.9], 'Name', 'loud');
fis = addMF(fis, 'alarm', 'sigmf', [12 pi/10], 'Name', 'beep');
fis = addRule(fis, [
    1 0, 1 1, 1, 1
    2 2, 2 1, 0.123456789012345678, 1
    3 0, 3 2, 1, 1
    -2 3, 3 2, 0.75, 2
    0 1, 1 0, 2/3, 1
    3 -1, 0 3, 1, 1
    1 4, 4 0, 1, 2
    ]);
end

function fis = vehicle(fis)
% Sugeno with constant and linear terms on two outputs.
fis = addInput(fis, [0 120], 'Name', 'speed');
fis = addMF(fis, 'speed', 'trapmf', [0 0 30 60], 'Name', 'slow');
fis = addMF(fis, 'speed', 'gaussmf', [15 75], 'Name', 'cruise');
fis = addMF(fis, 'speed', 'sigmf', [0.15 95], 'Name', 'fast');
fis = addInput(fis, [-10 10], 'Name', 'grade');
fis = addMF(fis, 'grade', 'linzmf', [-8 0], 'Name', 'down');
fis = addMF(fis, 'grade', 'trimf', [-4 0 4], 'Name', 'flat');
fis = addMF(fis, 'grade', 'linsmf', [0 8], 'Name', 'up');
fis = addOutput(fis, [0 1], 'Name', 'throttle');
fis = addMF(fis, 'throttle', 'constant', 0, 'Name', 'off');
fis = addMF(fis, 'throttle', 'linear', [0.002 0.01 0.1], 'Name', 'light');
fis = addMF(fis, 'throttle', 'constant', 0.5, 'Name', 'half');
fis = addMF(fis, 'throttle', 'linear', [1/300 0.02 0.3], 'Name', 'full');
fis = addOutput(fis, [-0.25 1], 'Name', 'brake');
fis = addMF(fis, 'brake', 'constant', 0, 'Name', 'none');
fis = addMF(fis, 'brake', 'constant', 0.3, 'Name', 'soft');
fis = addMF(fis, 'brake', 'linear', [0.004 -0.03 0], 'Name', 'hard');
fis = addRule(fis, [
    1 2, 2 1, 1, 1
    1 3, 4 1, 1, 1
    2 2, 3 1, 1, 1
    2 1, 1 2, 0.8, 1
    3 0, 1 3, 1, 1
    -1 1, 0 2, 1/3, 1
    0 3, 4 0, 0.6, 2
    3 -2, 2 3, 1, 2
    ]);
end

function grid = inputGrid(fis, n)
% Every combination of n equally spaced values per input range.
axes = arrayfun(@(v) linspace(v.Range(1), v.Range(2), n), fis.Inputs, 'UniformOutput', false);
mesh = cell(1, numel(axes));
[mesh{:}] = ndgrid(axes{:});
grid = cell2mat(cellfun(@(m) m(:), mesh, 'UniformOutput', false));
end
