% Evaluate .fis models with GNU Octave + fuzzy-logic-toolkit (readfis / evalfis).
%
% Driven by generators/octave_gen.py inside a Docker container; do not run by hand unless you know the layout:
%   /work/conformance  read-only checkout of the conformance folder
%   /work/io           scratch folder with jobs.txt and <suite>.in.csv, receives <suite>.out.csv and meta.txt
%
% jobs.txt: one job per line, tab separated:  suite <TAB> model path relative to conformance <TAB> num_points
% Every input row is evaluated separately; a row for which evalfis raises an error is written as "ERR".

pkg load fuzzy-logic-toolkit;
io = '/work/io';
conf = '/work/conformance';

info = pkg('describe', 'fuzzy-logic-toolkit');
meta = fopen([io '/meta.txt'], 'w');
fprintf(meta, 'octave=%s\n', version());
fprintf(meta, 'fuzzy-logic-toolkit=%s\n', info{1}.version);
fclose(meta);

jobs = fopen([io '/jobs.txt'], 'r');
while true
  line = fgetl(jobs);
  if ~ischar(line)
    break;
  end
  parts = strsplit(line, "\t");
  suite = parts{1};
  fis = readfis([conf '/' parts{2}]);
  num_points = str2double(parts{3});
  inputs = dlmread([io '/' suite '.in.csv'], ',');
  if isvector(inputs) && columns(fis.input) == 1
    inputs = inputs(:);
  end
  out = fopen([io '/' suite '.out.csv'], 'w');
  for i = 1:rows(inputs)
    try
      y = evalfis(inputs(i, :), fis, num_points);
      fields = arrayfun(@(v) sprintf('%.17g', v), y, 'UniformOutput', false);
    catch err
      fields = {'ERR'};
    end
    fprintf(out, '%s\n', strjoin(fields, ','));
  end
  fclose(out);
end
fclose(jobs);
