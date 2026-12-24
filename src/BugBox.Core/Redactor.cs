using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BugBox.Core;

public static class Redactor
{
    private static readonly Regex Email = new(
        @"[A-Z0-9._%+\-]+@[A-Z0-9.\-]+\.[A-Z]{2,}",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex WindowsUserPath = new(
        @"[A-Za-z]:\\Users\\[^\\/:*?""<>|\r\n]+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex UnixHomePath = new(
        @"/(?:home|Users)/[^/\s""']+",
        RegexOptions.Compiled);

    private static readonly Regex Bearer = new(
        @"\b(Bearer\s+)[A-Za-z0-9\-._~+/]+=*",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex KeyValueSecret = new(
        @"\b(password|passwd|pwd|secret|token|api[_-]?key|access[_-]?key|auth|authorization)\b(\s*[=:]\s*)([^\s""']+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex KnownTokens = new(
        @"\b(?:sk-[A-Za-z0-9]{10,}|ghp_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|xox[baprs]-[A-Za-z0-9\-]{10,}|AKIA[0-9A-Z]{16}|AIza[0-9A-Za-z\-_]{20,})\b",
        RegexOptions.Compiled);

    private static readonly Regex Jwt = new(
        @"\beyJ[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}\b",
        RegexOptions.Compiled);

    public static string Redact(string? input, RedactionReport report, IEnumerable<string>? extraSecrets = null)
    {
        if (string.IsNullOrEmpty(input))
            return input ?? "";

        var text = input;
        foreach (var secret in CollectIdentityValues(extraSecrets))
        {
            if (secret.Length < 2) continue;
            text = ReplaceLiteral(text, secret, ReplacementFor(secret), report, KindFor(secret));
        }

        text = ReplaceRegex(text, WindowsUserPath, @"C:\Users\[REDACTED_USER]", report, "homePath");
        text = ReplaceRegex(text, UnixHomePath, "/home/[REDACTED_USER]", report, "homePath");
        text = ReplaceRegex(text, Email, "[REDACTED_EMAIL]", report, "email");
        text = Bearer.Replace(text, m =>
        {
            Hit(report, "token");
            return m.Groups[1].Value + "[REDACTED_TOKEN]";
        });
        text = KeyValueSecret.Replace(text, m =>
        {
            Hit(report, "secret");
            return m.Groups[1].Value + m.Groups[2].Value + "[REDACTED_SECRET]";
        });
        text = ReplaceRegex(text, KnownTokens, "[REDACTED_TOKEN]", report, "token");
        text = ReplaceRegex(text, Jwt, "[REDACTED_TOKEN]", report, "token");
        return text;
    }

    public static IncidentDocument RedactDocument(IncidentDocument source, out RedactionReport report)
    {
        report = new RedactionReport { Applied = true };
        var json = JsonUtil.Serialize(source);
        var node = JsonNode.Parse(json) ?? new JsonObject();
        RedactNode(node, report);
        var redacted = JsonUtil.Deserialize<IncidentDocument>(node.ToJsonString()) ?? new IncidentDocument();
        redacted.Redaction = report;
        return redacted;
    }

    public static BufferSnapshot RedactSnapshot(BufferSnapshot source, out RedactionReport report)
    {
        report = new RedactionReport { Applied = true };
        var json = JsonUtil.Serialize(source);
        var node = JsonNode.Parse(json) ?? new JsonObject();
        RedactNode(node, report);
        return JsonUtil.Deserialize<BufferSnapshot>(node.ToJsonString()) ?? new BufferSnapshot();
    }

    private static void RedactNode(JsonNode? node, RedactionReport report)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(kv => kv.Key).ToList())
                {
                    if (obj[key] is JsonValue value && value.TryGetValue<string>(out var s))
                        obj[key] = Redact(s, report);
                    else
                        RedactNode(obj[key], report);
                }
                break;
            case JsonArray arr:
                for (var i = 0; i < arr.Count; i++)
                {
                    if (arr[i] is JsonValue value && value.TryGetValue<string>(out var s))
                        arr[i] = Redact(s, report);
                    else
                        RedactNode(arr[i], report);
                }
                break;
        }
    }

    private static IEnumerable<string> CollectIdentityValues(IEnumerable<string>? extraSecrets)
    {
        var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? v)
        {
            if (!string.IsNullOrWhiteSpace(v) && v.Length >= 2)
                values.Add(v);
        }

        Add(Environment.UserName);
        Add(Environment.GetEnvironmentVariable("USERNAME"));
        Add(Environment.GetEnvironmentVariable("USER"));
        Add(Environment.GetEnvironmentVariable("USERPROFILE"));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        if (extraSecrets != null)
        {
            foreach (var extra in extraSecrets)
                Add(extra);
        }

        return values.OrderByDescending(v => v.Length);
    }

    private static string KindFor(string secret)
    {
        if (secret.Contains('\\') || secret.Contains('/'))
            return "homePath";
        return "userName";
    }

    private static string ReplacementFor(string secret)
    {
        if (secret.Contains('\\') || secret.Contains('/'))
            return secret.Contains('\\') ? @"C:\Users\[REDACTED_USER]" : "/home/[REDACTED_USER]";
        return "[REDACTED_USER]";
    }

    private static string ReplaceLiteral(string text, string value, string replacement, RedactionReport report, string kind)
    {
        var comparison = StringComparison.OrdinalIgnoreCase;
        var index = 0;
        var sb = new StringBuilder();
        var hits = 0;
        while (true)
        {
            var found = text.IndexOf(value, index, comparison);
            if (found < 0)
            {
                sb.Append(text, index, text.Length - index);
                break;
            }
            sb.Append(text, index, found - index);
            sb.Append(replacement);
            index = found + value.Length;
            hits++;
        }
        if (hits > 0)
            Hit(report, kind, hits);
        return sb.ToString();
    }

    private static string ReplaceRegex(string text, Regex regex, string replacement, RedactionReport report, string kind)
    {
        return regex.Replace(text, _ =>
        {
            Hit(report, kind);
            return replacement;
        });
    }

    private static void Hit(RedactionReport report, string kind, int count = 1)
    {
        report.Hits.TryGetValue(kind, out var current);
        report.Hits[kind] = current + count;
    }
}
