using ErgApp.App.Tests.Fakes;
using ErgApp.App.Workout;
using ErgApp.App.Workout.Editor;

namespace ErgApp.App.Tests.Workout;

public sealed class WorkoutEditorViewModelTests
{
    public WorkoutEditorViewModelTests() => TestCulture.Use();

    [Fact]
    public void ANewSegment_StartsBlank_NotWithTheOneAddedBefore()
    {
        WorkoutEditorViewModel editor = new();
        BlockEditorViewModel block = editor.Blocks[0];
        block.StartComposingCommand.Execute(null);
        editor.Composer.Activities[2].ChooseCommand.Execute(null);
        editor.Composer.AmountText = "2000";
        editor.Composer.NotesText = "Brazos largos";
        editor.Composer.RestText = "1:00";
        block.ConfirmSegmentCommand.Execute(null);

        block.StartComposingCommand.Execute(null);

        Assert.Single(block.Segments);
        Assert.Equal(ActivityKind.Row, editor.Composer.Activity);
        Assert.Equal((string.Empty, string.Empty, string.Empty), (editor.Composer.AmountText, editor.Composer.NotesText, editor.Composer.RestText));
    }

    [Fact]
    public void EditingASegment_StillShowsWhatItHas()
    {
        WorkoutEditorViewModel editor = new();
        BlockEditorViewModel block = editor.Blocks[0];
        block.StartComposingCommand.Execute(null);
        editor.Composer.AmountText = "2000";
        editor.Composer.NotesText = "Brazos largos";
        block.ConfirmSegmentCommand.Execute(null);

        block.Segments[0].EditCommand.Execute(null);

        Assert.True(editor.Composer.IsEditing);
        Assert.Equal(("2000", "Brazos largos"), (editor.Composer.AmountText, editor.Composer.NotesText));
    }
}
