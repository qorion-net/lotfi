function matlab_eval(io, conf)
% Evaluate .fis models with MATLAB's readfis / evalfis for generators/matlab_gen.py (run it through that script).
%
%   io    scratch folder with jobs.txt and <suite>.in.csv; receives <suite>.out.csv, warnings.txt and meta.txt
%   conf  the conformance folder (model paths in jobs.txt are relative to it)
%
% jobs.txt: one job per line, tab separated: suite, model path, num_points (evalfisOptions NumSamplePoints).
% Every input row is evaluated separately and written with %.17g (fprintf ignores the locale); a row for which
% evalfis raises an error is written as "ERR". evalfis messages for inputs outside the range, outputs without a fired
% rule and empty output sets are switched off (they do not change the values). warnings.txt receives, per suite, the
% last warning readfis raised while reading the model (an empty field when there was none).

toolbox = ver('fuzzy');
meta = fopen(fullfile(io, 'meta.txt'), 'w');
fprintf(meta, 'matlab=%s\n', version());
fprintf(meta, 'release=%s\n', version('-release'));
fprintf(meta, 'toolbox=%s\n', toolbox.Version);
fclose(meta);

jobs = strsplit(strtrim(fileread(fullfile(io, 'jobs.txt'))), newline);
warnings = fopen(fullfile(io, 'warnings.txt'), 'w');
for j = 1:numel(jobs)
    parts = strsplit(strtrim(jobs{j}), sprintf('\t'));
    suite = parts{1};
    lastwarn('');
    fis = readfis(fullfile(conf, parts{2}));
    [message, id] = lastwarn;
    fprintf(warnings, '%s\t%s\t%s\n', suite, id, strrep(message, newline, ' '));
    options = evalfisOptions('NumSamplePoints', str2double(parts{3}), ...
        'OutOfRangeInputValueMessage', 'none', 'NoRuleFiredMessage', 'none', 'EmptyOutputFuzzySetMessage', 'none');
    rows = strsplit(strtrim(fileread(fullfile(io, [suite '.in.csv']))), newline);
    out = fopen(fullfile(io, [suite '.out.csv']), 'w');
    for i = 1:numel(rows)
        x = sscanf(rows{i}, '%f,')';
        try
            y = evalfis(fis, x, options);
            fields = arrayfun(@(v) sprintf('%.17g', v), y, 'UniformOutput', false);
        catch
            fields = {'ERR'};
        end
        fprintf(out, '%s\n', strjoin(fields, ','));
    end
    fclose(out);
end
fclose(warnings);
end
