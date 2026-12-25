namespace DrawingShowcase.Scenes;

internal static class SceneRegistry
{
    public static IReadOnlyList<IShowcaseScene> CreateAll() =>
    [
        new FinancialDashboardScene(),
        new PrecisionGaugeScene(),
        new BlueprintCadScene(),
        new PrimitivesAndPensScene(),
        new CurvesAndSplinesScene(),
        new LinearAndPathGradientsScene(),
        new HatchAndTextureBrushesScene(),
        new GraphicsPathStudioScene(),
        new RegionsAndClippingScene(),
        new TransformsAndMatrixScene(),
        new TypographyLayoutScene(),
        new BidiAndVerticalTextScene(),
        new BitmapAndPixelOpsScene(),
        new MultiFrameAndTiffScene(),
        new MetafileVectorStudioScene(),
        new ImageEffectsStudioScene(),
        new ImageAttributesStudioScene(),
        new PrintingAndBufferingScene(),
        new NativeInteropAndSpoolerScene(),
    ];
}
