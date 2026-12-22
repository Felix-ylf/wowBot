using System.Text.RegularExpressions;
namespace cn.felix.wowBot.Agent.Database;
public static class ReadOnlySqlPolicy {
    public static readonly HashSet<string> Functions = new(StringComparer.OrdinalIgnoreCase)
    {
        "count", "sum", "avg", "min", "max", "abs", "round", "coalesce", "nullif", "ifnull",
        "lower", "upper", "length", "substr", "substring", "trim", "replace", "instr", "like", "glob",
        "date", "datetime", "strftime", "julianday", "unixepoch", "date_trunc", "date_part",
        "extract", "to_char", "cast", "row_number", "rank", "dense_rank", "lag", "lead",
        "first_value", "last_value", "ntile", "percent_rank", "cume_dist", "stddev", "stddev_pop",
        "stddev_samp", "variance", "sqrt", "power", "floor", "ceil", "ceiling",
        "string_agg", "group_concat", "json_extract", "json_array_length"
    };
    private static readonly HashSet<string> SyntaxBeforeParenthesis = new(StringComparer.OrdinalIgnoreCase)
    { "as", "over", "in", "exists", "not", "filter", "select", "from", "where", "and", "or", "on", "by", "join", "using", "when", "then", "else", "distinct", "having" };
    // A conservative lexical guard supplements engine permissions; it is not the read-only boundary.
    public static void ValidateSql(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql) || sql.Length > 20000) throw new ArgumentException("SQL 不能为空且最多20000字符。");
        var tokens = new List<string>();
        for (int i = 0; i < sql.Length;)
        {
            if (char.IsWhiteSpace(sql[i])) { i++; continue; }
            if (sql[i] == '\'')
            {
                i++; var closed = false;
                while (i < sql.Length) { if (sql[i++] != '\'') continue; if (i < sql.Length && sql[i] == '\'') { i++; continue; } closed = true; break; }
                if (!closed) throw new ArgumentException("SQL 字符串未闭合。");
                tokens.Add("<literal>"); continue;
            }
            if (sql[i] == '"')
            {
                var start = ++i;
                while (i < sql.Length && sql[i] != '"') i++;
                if (i == sql.Length) throw new ArgumentException("SQL 标识符未闭合。");
                tokens.Add(sql[start..i]); i++; continue;
            }
            if (sql[i] is ';' or '$' or '\\' or '`' or '[' or ']' || (i + 1 < sql.Length && (sql.Substring(i, 2) is "--" or "/*" or "*/")))
                throw new ArgumentException("只接受一条不带分号、注释或特殊转义的 SELECT/WITH 查询。");
            if (char.IsLetter(sql[i]) || sql[i] == '_')
            {
                var start = i++;
                while (i < sql.Length && (char.IsLetterOrDigit(sql[i]) || sql[i] == '_')) i++;
                tokens.Add(sql[start..i]);
            }
            else tokens.Add(sql[i++].ToString());
        }
        if (tokens.Count == 0 || !(tokens[0].Equals("select", StringComparison.OrdinalIgnoreCase) || tokens[0].Equals("with", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("只允许 SELECT 或 WITH 查询。");
        var forbidden = new HashSet<string>("insert update delete merge drop alter create truncate attach detach pragma vacuum reindex analyze grant revoke copy call do execute into set reset load extension transaction begin commit rollback savepoint release returning lock information_schema sqlite_master sqlite_schema".Split(' '), StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (forbidden.Contains(token) || token.StartsWith("pg_", StringComparison.OrdinalIgnoreCase) || token.StartsWith("sqlite_", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("仅允许拍卖行只读分析，禁止管理语句和系统目录。");
            if (i + 1 < tokens.Count && tokens[i + 1] == "(" && Regex.IsMatch(token, "^[a-zA-Z_][a-zA-Z_0-9]*$")
                && !Functions.Contains(token) && !SyntaxBeforeParenthesis.Contains(token))
                throw new ArgumentException($"不支持函数或带列声明的 CTE：{token}。CTE 请使用 WITH name AS (...)。");
            if (i + 1 < tokens.Count && tokens[i + 1] == "(" && Functions.Contains(token) && i > 0 && tokens[i - 1] == ".")
                throw new ArgumentException("函数不允许指定自定义 schema。");
        }
    }

}