namespace ErgApp.App.Workout.Editor;

internal interface IBlockHost
{
    SegmentComposerViewModel Composer { get; }

    void OnBlockChanged();

    void Remove(BlockEditorViewModel block);

    void StartComposing(BlockEditorViewModel block);

    void StopComposing();

    void ShowProblem(string problem);
}
