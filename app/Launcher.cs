using System.ComponentModel;
using System.Diagnostics;

namespace TinyCalc;

/// <summary>Win+R style launching via ShellExecute.</summary>
public static class Launcher
{
    /// <summary>Returns null on success, otherwise an error message.</summary>
    public static string? Run(string input)
    {
        string expanded = Environment.ExpandEnvironmentVariables(input.Trim());
        var (file, args) = SplitCommandLine(expanded);
        if (file.Length == 0) return "入力が空です";
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = file,
                Arguments = args,
                UseShellExecute = true,
            };
            Process.Start(psi);
            return null;
        }
        catch (Win32Exception ex)
        {
            return ex.Message;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>Split "command args..." respecting double quotes around the command.</summary>
    public static (string file, string args) SplitCommandLine(string s)
    {
        s = s.Trim();
        if (s.Length == 0) return ("", "");
        if (s[0] == '"')
        {
            int end = s.IndexOf('"', 1);
            if (end > 0)
            {
                string file = s[1..end];
                string rest = s[(end + 1)..].Trim();
                return (file, rest);
            }
        }
        // URLs and paths without spaces are a single token.
        int sp = s.IndexOf(' ');
        if (sp < 0) return (s, "");
        return (s[..sp], s[(sp + 1)..].Trim());
    }
}
