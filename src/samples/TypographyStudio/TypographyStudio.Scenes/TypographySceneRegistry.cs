namespace TypographyStudio.Scenes;

public static class TypographySceneRegistry
{
    public static IReadOnlyList<ITypographyScene> CreateAll() =>
    [
        new FontAnatomySpecimenScene(),
        new HintingAndRasterizationScene(),
        new EditorialMultiColumnScene(),
        new AlignmentTrimmingHotkeysScene(),
        new CharacterRangesHighlightScene(),
        new TabularLedgerTabStopsScene(),
        new VectorPathTypographyScene(),
        new BrushAndClippedTextScene(),
        new TransformedCurvedTextScene(),
        new InternationalBidiVerticalScene(),
    ];
}
