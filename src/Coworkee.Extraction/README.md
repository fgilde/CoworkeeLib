# Coworkee.Extraction

Document data extraction for Coworkee apps: the text of PDFs, Office files, mails, scans and pictures (Apache Tika with OCR), the values of a schema
extracted with the app's AI model (structured output, evidence per field), stored next to the document, corrected by people, and PDFs and pictures in
the import wizard.

```csharp
services.AddDocumentExtraction(e => e.AddSchema(ExtractionSchema.For<Invoice>("invoice")));
services.AddDocumentSource<HubDocumentSource>("hub-document");
```

## Install

```bash
dotnet add package Coworkee.Extraction
```

## Docs

- [Coworkee.Extraction](https://framework.coworkee.de/modules/extraction/)
