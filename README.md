# Metrology.Arshin

Standalone FGIS Arshin integration library for metrology projects.

## Projects

- `src/Metrology.Arshin`: RestSharp-based FGIS Arshin client, request/response DTOs, request throttling, resilience registration, and generated XML import models.
- `tests/Metrology.Arshin.Tests`: unit tests for Arshin client parsing and XML DTOs.

## Reference Files

- `arshin_sources`: official Arshin API documentation, XSD files, and export examples.
- `arshin_oktava111`: Oktava 111 reference documents used while validating Arshin data and source formats.

## Arshin XML Models

XML import models are generated from the official XSD files with the local
`dotnet-xscgen` tool declared in `.config/dotnet-tools.json`.

Regenerate current models from this directory:

```powershell
dotnet tool restore
dotnet xscgen --output src\Metrology.Arshin\XmlImport\V2022 --namespace 'urn://fgis-arshin.gost.ru/module-verifications/import/2020-06-19=Metrology.Arshin.XmlImport.V2022' --nullable --separateFiles --collectionType 'System.Collections.Generic.List`1' --collectionSettersMode Public --netCore arshin_sources\import-2022-12-21.xsd
dotnet xscgen --output src\Metrology.Arshin\XmlImport\V2020 --namespace 'urn://fgis-arshin.gost.ru/module-verifications/import/2020-06-19=Metrology.Arshin.XmlImport.V2020' --nullable --separateFiles --collectionType 'System.Collections.Generic.List`1' --collectionSettersMode Public --netCore arshin_sources\import-2020-06-19.xsd
```

## Tests

```powershell
dotnet test .\Metrology.Arshin.sln
```
