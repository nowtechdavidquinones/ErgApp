namespace ErgApp.App.Workout.Editor;

internal interface IBlockHost
{
    SegmentComposerViewModel Composer { get; }

    void OnBlockChanged();

    void Remove(BlockEditorViewModel block);

    void StartComposing(BlockEditorViewModel block);

    void StartEditing(BlockEditorViewModel block, SegmentItemViewModel item);

    void StopComposing();

    void ShowProblem(string problem);
}
