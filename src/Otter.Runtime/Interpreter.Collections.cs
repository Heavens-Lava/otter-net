using Otter.Language;

namespace Otter.Runtime;

public sealed partial class Interpreter
{
    sealed record Closure(InlineExpr Function, Scope Captured);
    public Action<int>? CollectionWorkHook { get; init; }

    object? InvokeInline(Closure closure, object?[] args)
    {
        var fn = closure.Function;
        if (callDepth >= 250) throw RuntimeError("Too many nested calls.", fn.Line);
        var local = new Scope(closure.Captured);
        for (int i = 0; i < args.Length; i++) local.SetLocal(fn.Parameters[i], args[i]);
        callDepth++;
        try { return Evaluate(fn.Body, local); }
        finally { callDepth--; }
    }

    object? EvaluateCollection(CollectionExpr query, Scope outer)
    {
        if (Evaluate(query.Source, outer) is not OtterList input)
            throw RuntimeError("Expected a list for this collection expression.", query.Line);
        var items = new OtterList(input);
        foreach (var stage in query.Stages)
        {
            object? Apply(object? item)
            {
                CollectionWorkHook?.Invoke(stage.Line);
                if (stage.Argument is InlineExpr fn)
                    return InvokeInline(new Closure(fn, outer), new[] { item });
                var local = new Scope(outer);
                if (item is OtterThing thing)
                    foreach (string key in thing.PropertyNames)
                        local.SetLocal(key, thing.ReadProperty(key));
                local.SetLocal("it", item);
                return Evaluate(stage.Argument!, local);
            }

            switch (stage.Operation)
            {
                case "where": case "filter":
                    bool Test(object? item) => Values.IsTruthy(Apply(item));
                    if (stage == query.Stages[^1])
                    {
                        if (query.Terminal == "all") return items.All(Test);
                        if (query.Terminal == "any") return items.Any(Test);
                        if (query.Terminal == "none") return !items.Any(Test);
                    }
                    items = new OtterList(items.Where(Test));
                    break;
                case "select": case "map":
                    items = new OtterList(items.Select(Apply));
                    break;
                case "sort": case "ordered":
                    var comparer = Comparer<object?>.Create(CompareForSort);
                    items = new OtterList(stage.Descending
                        ? items.OrderByDescending(Apply, comparer)
                        : items.OrderBy(Apply, comparer));
                    break;
                case "take": case "skip":
                    if (Evaluate(stage.Argument!, outer) is not double n ||
                        !double.IsFinite(n) || n != Math.Truncate(n) || n < 0 || n > int.MaxValue)
                        throw RuntimeError($"{stage.Operation} needs a nonnegative whole number.", stage.Line);
                    items = new OtterList(stage.Operation == "take" ? items.Take((int)n) : items.Skip((int)n));
                    break;
                case "reduce":
                    if (items.Count == 0) return null;
                    var reducer = new Closure((InlineExpr)stage.Argument!, outer);
                    object? acc = items[0];
                    for (int index = 1; index < items.Count; index++)
                    {
                        CollectionWorkHook?.Invoke(stage.Line);
                        acc = InvokeInline(reducer, new[] { acc, items[index] });
                    }
                    return acc;
                case "group":
                    var groups = new OtterList();
                    foreach (var group in items.GroupBy(Apply))
                    {
                        var row = new OtterThing("thing");
                        row.WriteProperty("key", group.Key);
                        row.WriteProperty("items", new OtterList(group));
                        groups.Add(row);
                    }
                    items = groups;
                    break;
                case "distinct":
                    var keys = new HashSet<object?>();
                    var unique = new OtterList();
                    foreach (var item in items)
                    {
                        CollectionWorkHook?.Invoke(stage.Line);
                        if (keys.Add(item)) unique.Add(item);
                    }
                    items = unique;
                    break;
                default:
                    throw RuntimeError("Unknown collection operation.", stage.Line);
            }
        }

        switch (query.Terminal)
        {
            case null: return items;
            case "first": return items.FirstOrDefault();
            case "last": return items.LastOrDefault();
            case "count": return (double)items.Count;
            case "any": return items.Count != 0;
            case "none": return items.Count == 0;
            case "all": return items.All(Values.IsTruthy);
        }
        if (items.Count == 0) return query.Terminal == "sum" ? 0d : null;
        double result = 0;
        for (int i = 0; i < items.Count; i++)
        {
            CollectionWorkHook?.Invoke(query.Line);
            if (!Values.TryNumber(items[i], out double number))
                throw RuntimeError($"{query.Terminal} needs numeric values.", query.Line);
            result = query.Terminal switch
            {
                "maximum" => i == 0 ? number : Math.Max(result, number),
                "minimum" => i == 0 ? number : Math.Min(result, number),
                _ => result + number
            };
        }
        return query.Terminal == "average" ? result / items.Count : result;
    }
}
