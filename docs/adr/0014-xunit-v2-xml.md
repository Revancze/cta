# ADR-0014: xUnit v2 XML

- Stav: Přijato
- Datum: 2026-12-18

## Kontext

`dotnet test` tento formát sám nevytvoří. Píše ho `xunit.console`, runner xunit.v3 a logger
XunitXml.TestLogger a každý z nich se v detailech liší.

## Rozhodnutí

Parser se řídí skutečnými reporty ze všech tří nástrojů:

- Plné jméno je `name`. Když má `method` parametry, skládá se z `type` a `method`, protože
  logger parametry ze jména vynechává.
- `Fail` je vždy Failed, stejně jako v TRX z xUnitu.
- `TestTimeoutException` dává detail `Timeout`.
- Počty se sčítají přes všechna sestavení a kontrolují se jen ty, které nástroj uvádí.
- Selhaný úklid v `<errors>` verdikt nemění. Chyba typu `fatal` report odmítne.

## Důsledky

- Stejný test má ve všech zdrojích i v TRX stejné jméno a stejný otisk chyby.
- Selhaný úklid se zatím nikam neukládá.
- `fatal` je ověřený jen ručně psaným XML, ve skutečném reportu nevznikl.
- Na .NET Framework v lokalizovaném prostředí otisk chyby nemá první rámec.
