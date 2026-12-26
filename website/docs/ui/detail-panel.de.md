# Detailbereich

`CoworkeeDetailPanel<TKey>` zeigt die Details eines Eintrags aus einem Board oder einer Liste in einem Bereich, der von rechts hereinfährt. Er ist an einen Query-Parameter gebunden: `/board?item=42` öffnet Eintrag 42, deshalb funktionieren Links, Neuladen und die Zurück-Taste. Auf Smartphones nimmt er den ganzen Bildschirm ein. Mit Escape, der Schließen-Schaltfläche oder einem Klick daneben schließt du ihn.

```razor
<CoworkeeDetailPanel @ref="_panel" TKey="Guid" Width="560px" KeyChanged="_ => LoadAsync()">
    <Title>@_cards.FirstOrDefault(c => c.Id == context)?.Title</Title>
    <Actions>
        <MudIconButton Icon="@Icons.Material.Outlined.Edit" aria-label="@L["Edit"]" OnClick="() => EditAsync(context)" />
    </Actions>
    <ChildContent>
        <CardDetails CardId="context" />
    </ChildContent>
</CoworkeeDetailPanel>

@code {
    private CoworkeeDetailPanel<Guid> _panel = null!;

    private void Show(Card card) => _panel.Open(card.Id);
}
```

| Parameter | |
|---|---|
| `QueryParameter` | der Name in der Adresse, standardmäßig `item`; zwei Bereiche auf einer Seite brauchen zwei Namen |
| `Width` | die Breite auf breiteren Bildschirmen, standardmäßig `520px`; auf schmaleren nimmt der Bereich die ganze Breite ein |
| `Title`, `Actions`, `ChildContent` | Fragmente mit dem Schlüssel des offenen Eintrags als `context`: der Kopftext, Schaltflächen links neben Schließen, der scrollende Inhalt |
| `KeyChanged` | wird mit dem Schlüssel des geöffneten Eintrags ausgelöst, beim Schließen mit dem Standardwert, z. B. um das Board neu zu laden |

`TKey` ist jeder Typ mit `IParsable<TKey>` (`Guid`, `int`, `string`). Lässt sich ein Wert nicht parsen, bleibt der Bereich geschlossen. `Open(key)` legt einen Verlaufseintrag an, die Zurück-Taste schließt den Bereich also wieder; beim Schließen wird der Eintrag ersetzt. Ein einfacher Link auf `?item={id}` geht ebenso. `IsOpen` und `Key` geben den aktuellen Zustand an. Beim Öffnen bekommt der Bereich den Fokus, deshalb wirkt Escape sofort, und Screenreader beginnen darin.
