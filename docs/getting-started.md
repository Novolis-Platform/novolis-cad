# Getting started

```bash
dotnet add package Novolis.Cad.Primitives
```

Author `.cadjson` documents with `CadDocument` / `CadEntity`, with the fluent workplane API in `Novolis.Cad.Query`, or with named-face bodies. See [named-faces.md](named-faces.md).

For command-line modeling, install the tool and edit an existing document:

```powershell
dotnet tool install --global Novolis.Cad.Cli
novolis-cad add D:\parts\plate.cadjson box --name plate --width 0.080 --depth 0.060 --height 0.010 --json
novolis-cad hole D:\parts\plate.cadjson --name plate --face top --diameter 0.008 --json
novolis-cad draw D:\parts\plate.cadjson --out D:\parts\plate-drawing.svg --views front,right,top
```

See [cli.md](cli.md). Load schemas from `novolis-governance/schemas/cad`. For the Avalonia editor and session hosts, use `Novolis.Avalonia.Cad`.
