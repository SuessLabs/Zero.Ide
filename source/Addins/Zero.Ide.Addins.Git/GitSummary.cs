// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Threading;
using System.Threading.Tasks;

namespace Zero.Ide.Addins.Git;

/// <summary>Local status of a working tree. Missing upstream counts are distinct from zero.</summary>
internal sealed record GitSummary(string Branch, int Files, int? Behind, int? Ahead)
{
  /// <summary>Reads all three statistics in one local Git invocation without fetching.</summary>
  internal static async Task<GitSummary?> ReadAsync(string directory, bool countFiles, bool countCommits, CancellationToken token)
  {
    var result = await GitStatus.RunAsync(directory,
      ["status", "--porcelain=v2", "--branch", "-z",
       countCommits ? "--ahead-behind" : "--no-ahead-behind",
       countFiles ? "--untracked-files=all" : "--untracked-files=no"], token)
      .ConfigureAwait(false);

    return result.ExitCode == 0 ? Parse(result.Output) : null;
  }

  /// <summary>Counts each porcelain record once, skipping the extra source path of a rename or copy.</summary>
  internal static GitSummary? Parse(string output)
  {
    const string head = "# branch.head ";
    const string counts = "# branch.ab +";

    string? branch = null;
    int? ahead = null, behind = null;
    var files = 0;
    var skipOriginal = false;

    foreach (var range in output.AsSpan().Split('\0'))
    {
      var entry = output.AsSpan(range);
      if (skipOriginal)
      {
        skipOriginal = false;
        continue;
      }

      if (entry.StartsWith(head, StringComparison.Ordinal))
      {
        branch = entry[head.Length..].ToString();

        if (branch == "(detached)")
          branch = "Detached HEAD";
      }
      else if (entry.StartsWith(counts, StringComparison.Ordinal))
      {
        var values = entry[counts.Length..];
        var separator = values.IndexOf(" -", StringComparison.Ordinal);

        if (separator > 0 && int.TryParse(values[..separator], out var a) && int.TryParse(values[(separator + 2)..], out var b))
          (ahead, behind) = (a, b);
      }
      else if (entry.Length > 1 && entry[0] is '1' or '2' or 'u' or '?')
      {
        files++;
        skipOriginal = entry[0] == '2';
      }
    }

    return string.IsNullOrEmpty(branch) ? null : new GitSummary(branch, files, behind, ahead);
  }
}
