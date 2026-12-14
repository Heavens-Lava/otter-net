namespace Otter.Language;

// An opt-in token stream leaves the frozen 1.0.1 token kinds unchanged.
internal sealed class PreviewTokens : List<Token> { }

public sealed class InlineExpr(string[] parameters, Expr body, int line) : Expr(line)
{
    public string[] Parameters { get; } = parameters;
    public Expr Body { get; } = body;
}

public sealed class CollectionStep(string operation, Expr? argument, bool descending, int line) : Node(line)
{
    public string Operation { get; } = operation;
    public Expr? Argument { get; } = argument;
    public bool Descending { get; } = descending;
}

public sealed class CollectionExpr(Expr source, List<CollectionStep> stages, string? terminal, int line) : Expr(line)
{
    public Expr Source { get; } = source;
    public List<CollectionStep> Stages { get; } = stages;
    public string? Terminal { get; } = terminal;
}

public sealed class InlineListExpr(List<Expr> items, int line) : Expr(line)
{
    public List<Expr> Items { get; } = items;
}

public sealed partial class Parser
{
    string[]? previewParameters;
    bool readingPreviewBody;
    Expr ReadPreviewBody()
    {
        readingPreviewBody = true;
        try { return ReadCondition(false); }
        finally { readingPreviewBody = false; }
    }
    static bool Word(Token? t, params string[] options) =>
        t != null && t.Kind != TokenKind.String && SameAny(t.Text, options);
    static bool Stage(Token? t) => Word(t, "where", "filter", "map", "select", "ordered", "sort", "take", "skip", "distinct", "group", "reduce", "|>");
    bool AggregateAhead() => IsAt(1, TokenKind.Of) &&
        Word(Current, "sum", "count", "average", "minimum", "maximum", "first", "last", "any", "all", "none");
    bool PreviewAhead() => AggregateAhead() || Word(Current, "distinct", "(") ||
        Word(At(1), "gives") || Stage(At(1));

    InlineExpr ReadInline()
    {
        Token start = Current;
        bool grouped = Word(Current, "(");
        if (grouped) Read();
        var names = new List<string>();
        while (true)
        {
            if (Current.Kind is not (TokenKind.Identifier or TokenKind.A) || !char.IsLetter(Current.Text[0]))
                throw Error("Expected an inline parameter name.", Current);
            if (names.Contains(Current.Text)) throw Error("Each parameter needs a different name.", Current);
            names.Add(Read().Text);
            if (!grouped || !Word(Current, ",")) break;
            Read();
        }
        if (grouped)
        {
            if (!Word(Current, ")")) throw Error("Expected ')' after the parameters.", Current);
            Read();
        }
        if (!Word(Current, "gives")) throw Error("Expected 'gives' before the function body.", Current);
        Read();
        var previous = previewParameters;
        previewParameters = names.ToArray();
        try { return new InlineExpr(previewParameters, ReadPreviewBody(), start.Line); }
        finally { previewParameters = previous; }
    }

    Stmt ReadPreviewAssignment(Token name)
    {
        Expr value;
        if (Word(Current, "(") || Word(At(1), "gives"))
        {
            value = ReadInline();
        }
        else if (IsAt(1, TokenKind.And) || Word(At(1), ","))
        {
            var items = new List<Expr> { ReadValue() };
            while (Is(TokenKind.And) || Word(Current, ","))
            {
                Read();
                items.Add(ReadValue());
            }
            value = new InlineListExpr(items, name.Line);
        }
        else
        {
            string? terminal = null;
            if (AggregateAhead())
            {
                terminal = Read().Text.ToLowerInvariant();
                Read();
            }
            var stages = new List<CollectionStep>();
            bool distinct = Word(Current, "distinct");
            if (distinct) Read();
            Expr source = ReadValue();
            if (distinct) stages.Add(new("distinct", null, false, name.Line));
            while (Stage(Current))
            {
                if (Word(Current, "|>"))
                {
                    Read();
                    if (!Stage(Current) || Word(Current, "|>")) throw Error("Expected a collection operation after '|>'.", Current);
                }
                Token op = Read();
                string kind = op.Text.ToLowerInvariant();
                bool desc = false;
                Expr? arg = null;
                if (kind == "reduce")
                {
                    if (terminal != null) throw Error("Use reduce without another aggregate.", op);
                    var reducer = ReadInline();
                    if (reducer.Parameters.Length != 2) throw Error("Use two parameters for reduce.", op);
                    stages.Add(new(kind, reducer, false, op.Line));
                    break;
                }
                if (kind == "group")
                {
                    Expect(TokenKind.By, "Expected 'by' before the group key.");
                    arg = ReadConditionOperand();
                }
                else if (kind is "ordered" or "sort")
                {
                    Expect(TokenKind.By, "Expected 'by' before the sort key.");
                    arg = ReadConditionOperand();
                    desc = Word(Current, "descending");
                    if (desc || Word(Current, "ascending")) Read();
                }
                else if (kind is "take" or "skip") arg = ReadValue();
                else if (kind != "distinct")
                {
                    if (Word(Current, "("))
                    {
                        Read();
                        var fn = ReadInline();
                        if (fn.Parameters.Length != 1) throw Error("Use one parameter per item.", op);
                        if (!Word(Current, ")")) throw Error("Expected ')' after the inline function.", Current);
                        Read();
                        arg = fn;
                    }
                    else if ((kind is "map" or "filter") && Current.Kind != TokenKind.String && knownFunctions.TryGetValue(Current.Text, out var arity))
                    {
                        if (arity != 1) throw Error("Expected a one-argument function.", Current);
                        arg = new CallExpr(Read().Text, new[] { new VariableExpr("it", op.Line) }, op.Line);
                    }
                    else arg = ReadPreviewBody();
                }
                stages.Add(new(kind, arg, desc, op.Line));
                if (terminal == "all" && (kind is "where" or "filter") && Stage(Current))
                    throw Error("Put the predicate last when using all of.", Current);
            }
            value = new CollectionExpr(source, stages, terminal, name.Line);
        }
        Expect(TokenKind.Newline, "Expected the collection or function definition to end here.");
        if (value is InlineExpr function) knownFunctions[name.Text] = function.Parameters.Length;
        return new AssignStmt(new VariableExpr(name.Text, name.Line), value, name.Line);
    }
}
