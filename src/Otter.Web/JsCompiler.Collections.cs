using Otter.Language;
using System.Text;

namespace Otter.Web;

sealed partial class JsCompiler
{
    // '$' is not an Otter identifier character. Generated locals cannot shadow user names.
    Dictionary<string, string>? inlineNames;
    bool implicitItem;

    string InlineFunction(InlineExpr fn)
    {
        var previous = inlineNames;
        var names = new Dictionary<string, string>();
        for (int i = 0; i < fn.Parameters.Length; i++) names[fn.Parameters[i]] = "$arg" + i;
        inlineNames = names;
        try { return $"(({string.Join(", ", names.Values)}) => ({Expression(fn.Body)}))"; }
        finally { inlineNames = previous; }
    }

    string Selector(Expr body)
    {
        if (body is InlineExpr fn) return InlineFunction(fn);
        bool previous = implicitItem;
        implicitItem = true;
        try { return $"($item => ({Expression(body)}))"; }
        finally { implicitItem = previous; }
    }

    string Collection(CollectionExpr query)
    {
        var js = new StringBuilder("(() => { let $rows = ").Append(Expression(query.Source)).AppendLine(";");
        js.AppendLine("""
            if (!Array.isArray($rows)) throw new Error("Expected a list for this collection expression.");
            $rows = $rows.slice();
            const $truth = v => Array.isArray(v) ? v.length > 0 : !!v;
            const $numeric = v => typeof v === 'number' || (typeof v === 'string' && v.trim() !== '' && !Number.isNaN(Number(v)));
            const $compare = (a,b) => $numeric(a) && $numeric(b) ? Number(a)-Number(b) : String(a)<String(b) ? -1 : String(a)>String(b) ? 1 : 0;
            """);
        foreach (var step in query.Stages)
        {
            switch (step.Operation)
            {
                case "filter": case "where":
                    string predicate = Selector(step.Argument!);
                    if (step == query.Stages[^1] && query.Terminal is "any" or "none" or "all")
                    {
                        string test = query.Terminal == "all" ? "every" : "some";
                        string invert = query.Terminal == "none" ? "!" : "";
                        return js.Append($"return {invert}$rows.{test}($v => $truth({predicate}($v))); }})()").ToString();
                    }
                    js.AppendLine($"$rows = $rows.filter($v => $truth({predicate}($v)));");
                    break;
                case "map": case "select":
                    js.AppendLine($"$rows = $rows.map({Selector(step.Argument!)});");
                    break;
                case "sort": case "ordered":
                    string direction = step.Descending ? "-1" : "1";
                    js.AppendLine($"$rows = $rows.map($v => [$v,{Selector(step.Argument!)}($v)]).sort((a,b) => {direction}*$compare(a[1],b[1])).map(pair => pair[0]);");
                    break;
                case "take": case "skip":
                    js.AppendLine($"{{ const $n = {Expression(step.Argument!)};");
                    js.AppendLine("if (!Number.isInteger($n) || $n < 0 || $n > 2147483647) throw new Error('Expected a nonnegative whole number.');");
                    js.AppendLine(step.Operation == "take" ? "$rows = $rows.slice(0,$n); }" : "$rows = $rows.slice($n); }");
                    break;
                case "reduce":
                    return js.Append("return $rows.length ? $rows.reduce(").Append(InlineFunction((InlineExpr)step.Argument!))
                        .Append(") : null; })()").ToString();
                case "group":
                    js.AppendLine($"{{ const $groups = new Map(); const $keyOf = {Selector(step.Argument!)};");
                    js.AppendLine("""
                        for (const $value of $rows) {
                            const $key = $keyOf($value);
                            if (!$groups.has($key)) $groups.set($key, []);
                            $groups.get($key).push($value);
                        }
                        $rows = Array.from($groups, ([key, items]) => ({
                            __otterThing: true, typeName: 'thing', order: ['key', 'items'], props: { key, items }
                        })); }
                        """);
                    break;
                case "distinct":
                    js.AppendLine("$rows = [...new Set($rows)];");
                    break;
            }
        }
        string result = query.Terminal switch
        {
            null => "$rows",
            "count" => "$rows.length",
            "first" => "$rows[0] ?? null",
            "last" => "$rows.at(-1) ?? null",
            "any" => "$rows.length > 0",
            "none" => "$rows.length === 0",
            "all" => "$rows.every($truth)",
            "sum" => "$rows.reduce((a,b)=>a+b,0)",
            "average" => "$rows.length ? $rows.reduce((a,b)=>a+b,0)/$rows.length : null",
            "minimum" => "$rows.length ? $rows.reduce((a,b)=>Math.min(a,b)) : null",
            "maximum" => "$rows.length ? $rows.reduce((a,b)=>Math.max(a,b)) : null",
            _ => throw WebError("Unknown collection operation.", query.Line)
        };
        if (query.Terminal is "sum" or "average" or "maximum" or "minimum")
            js.AppendLine("if (!$rows.every($numeric)) throw new Error('Expected numeric values.'); $rows = $rows.map(Number);");
        return js.Append("return ").Append(result).Append("; })()").ToString();
    }
}
