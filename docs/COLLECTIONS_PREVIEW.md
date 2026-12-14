# Otter 1.1 preview - Collections and inline functions

Start a standalone Otter file with exactly `# otter 1.1` on line one.
The default remains 1.0.1. Use the local C# engine for this preview.

```otter
# otter 1.1
numbers are 1 and 2 and 3 and 4 and 5
double is x gives x times 2
answers are numbers where it >= 3 map double
say answers
```

The output is `6, 8, 10`. Each stage produces a new list. Objects in
the list keep their identity. Stages run in the order written.

## Work with objects

```otter
# otter 1.1
ada is a thing with name "Ada", score 40, alive true
ben is a thing with name "Ben", score 91, alive false
cy is a thing with name "Cy", score 70, alive true
players are ada and ben and cy
leaders are players where alive and score >= 40 ordered by score descending take 2 select name
say leaders
total is sum of players select score
say total
best is first of players ordered by score descending
say name of best
eligible is p gives score of p >= 60
matches are players filter eligible select name
say matches
```

The first line of output is `Cy, Ada`. In a selector or predicate, `it`
means the current item. Its fields shadow outer names. Use a named parameter
to make the distinction explicit, as in `filter (p gives score of p >= cutoff)`.
Inline functions capture their defining scope by reference. Declare them
before calling them. Use `plus` or `+` for addition inside a function body.
Use `and` to combine predicates.

## Combine steps

```otter
# otter 1.1
numbers are 1 and 2 and 3 and 4 and 5
results are numbers
    |> filter (x gives x > 2)
    |> map (x gives x * 3)
say results
```

| Expression | Behavior |
|---|---|
| `xs where it > 0` or `xs filter positive` | Keep matching items |
| `xs select it times 2` or `xs map double` | Transform each item |
| `xs ordered by score descending` | Stable sort, ascending by default |
| `xs skip 2 take 3` | Slice with nonnegative whole numbers |
| `distinct xs` | Keep the first occurrence of each key |
| `xs group by category` | Return groups with `key` and `items` in encounter order |
| `xs reduce (a, b) gives a plus b` | Fold from the first item, returning gone on empty input |
| `sum of xs select amount` | Add the projected numbers, starting at zero |
| `count of xs where it > 0` | Count the final list |
| `average of xs`, `minimum of xs`, `maximum of xs` | Numeric aggregates, returning gone on empty input |
| `first of xs`, `last of xs` | Return gone on empty input |
| `any of xs where it > 0`, `none of xs where it > 0`, `all of xs where it > 0` | Short-circuit the final predicate. On empty input the results are false, true and true |

Use these expressions on the right of a variable assignment. Use `are`
for collections and `is` for scalars or functions. Collection sources are
single values. Assign complex intermediate expressions to variables first.
The preview supports single-expression functions and named callbacks for
map and filter. General higher-order function arguments and arbitrary nested
query syntax are outside this preview. Grouping and distinct use type-sensitive
keys. Prefer numbers, text and booleans for portable keys.

## Run the checked examples

From the repository root with .NET 10 installed, run the following commands.

```powershell
dotnet build src/Otter.Cli -c Release
dotnet src/Otter.Cli/bin/Release/net10.0/otter.dll run tests/playground/preview/leaderboard.ot
dotnet src/Otter.Cli/bin/Release/net10.0/otter.dll run tests/playground/preview/functions.ot
dotnet src/Otter.Cli/bin/Release/net10.0/otter.dll run tests/playground/preview/aggregates.ot
```

For the browser checks, build the CLI first. Node.js and a Chrome or Edge browser are required.

```powershell
node tools/build-playground-wasm.mjs
node tests/playground/test_wasm_cli_parity.mjs
python tools/serve-winterhaven.py
```

Open [Winterhaven collections](http://127.0.0.1:8877/winterhaven.html#collections)
to change the filter and watch the cabin count update.
