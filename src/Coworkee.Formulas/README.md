# Coworkee.Formulas

The formula language of Coworkee's dynamic entities, without dependencies: the server computes formulas before a record is saved, the
WebAssembly client computes them live in the edit dialog, both with the same parser and functions.

```csharp
var formula = Formula.Parse("if({Volume} > 10, round({Volume} * const(\"Rate\"), 2), 0)");
var value = formula.Evaluate(context, FormulaScope.On(today)); // context: IFormulaContext answers {Property}, {Reference.Property}, const, children
var reads = formula.Paths;   // what it reads ({owner.Name} too); FormulaOrder.Sort orders the formulas of a record and finds cycles
```

- Values: numbers (decimal), text, dates, flags, null; arithmetic, comparisons, `and`/`or`/`not`, `&` joins texts.
- Functions: `if`, `coalesce`, `min`, `max`, `sum`, `avg`, `count`, `abs`, `round`, `floor`, `ceiling`, `today`, `date`, `year`, `month`, `day`,
  `addDays`, `addMonths`, `days`, `months`, `len`, `upper`, `lower`, `const("name")` (the value valid on the record's date), `on(date, expression)`.
- `children("Positions").Amount` are the values of the records that belong to this one, for `sum`, `count`, `min`, `max`, `avg`.
- A formula that cannot be computed throws `FormulaException` with a kind (`FormulaException.TextOf(kind)` is the text for people); the
  record names the field, nothing is swallowed.

## Install

```bash
dotnet add package Coworkee.Formulas
```

## Documentation

- [Dynamic entities](https://framework.coworkee.de/modules/dynamic-entities/): value lists, formulas, time series
- [All packages](https://framework.coworkee.de/reference/packages/)
