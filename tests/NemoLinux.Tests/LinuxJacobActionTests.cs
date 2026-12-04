using NemoLinux;
using NemoPc.Core.Homework;

namespace NemoLinux.Tests;

public sealed class LinuxJacobActionTests
{
    [Fact]
    public void Blocked_action_targets_only_an_unmarked_selected_homework()
    {
        Assert.Null(LinuxJacobPanel.BlockedCommand(null, blockedSent: false));
        Assert.Null(LinuxJacobPanel.BlockedCommand("  ", blockedSent: false));
        Assert.Null(LinuxJacobPanel.BlockedCommand("homework-42", blockedSent: true));
        Assert.Equal(new JacobCommand.Blocked("homework-42"), LinuxJacobPanel.BlockedCommand("homework-42", blockedSent: false));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void Homework_move_commands_target_the_clicked_item(int direction)
    {
        Assert.Equal(new JacobCommand.Move("homework-42", direction), LinuxJacobPanel.MoveCommand("homework-42", direction));
    }

    [Fact]
    public void Homework_move_commands_reject_missing_ids_and_nonadjacent_directions()
    {
        Assert.Null(LinuxJacobPanel.MoveCommand(null, 1));
        Assert.Null(LinuxJacobPanel.MoveCommand("  ", -1));
        Assert.Null(LinuxJacobPanel.MoveCommand("homework-42", 0));
        Assert.Null(LinuxJacobPanel.MoveCommand("homework-42", 2));
    }

    [Theory]
    [InlineData(HomeworkStatus.Todo)]
    [InlineData(HomeworkStatus.Doing)]
    [InlineData(HomeworkStatus.Postponed)]
    [InlineData(HomeworkStatus.Done)]
    public void Status_commands_target_the_current_homework(HomeworkStatus status)
    {
        Assert.Equal(new JacobCommand.SetStatus("homework-42", status), LinuxJacobPanel.StatusCommand("homework-42", status));
        Assert.Null(LinuxJacobPanel.StatusCommand(null, status));
        Assert.Null(LinuxJacobPanel.StatusCommand("  ", status));
    }

    [Fact]
    public void Journal_lines_show_local_timestamps_and_keep_source_order()
    {
        var firstAt = new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);
        var secondAt = firstAt.AddMinutes(5);
        var lines = LinuxJacobPanel.JournalLines([
            new JournalEntry(firstAt, "status", "En cours"),
            new JournalEntry(secondAt, "focus", "5 minutes de concentration")
        ]);

        Assert.Equal(2, lines.Count);
        Assert.Equal($"{firstAt.ToLocalTime():g} · En cours", lines[0]);
        Assert.Equal($"{secondAt.ToLocalTime():g} · 5 minutes de concentration", lines[1]);
    }

    [Fact]
    public void Homework_attachment_names_are_displayed_in_source_order()
    {
        var names = LinuxJacobPanel.AttachmentNames([
            new HomeworkAttachment("Fiche dérivées.pdf", 12000),
            new HomeworkAttachment("Exercices.pdf", 8000)
        ]);

        Assert.Equal(["Fiche dérivées.pdf", "Exercices.pdf"], names);
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, " Ce devoir se rend en ligne, là-bas.")]
    public void Online_submission_notice_matches_the_homework_flag(bool submitOnline, string expected)
    {
        Assert.Equal(expected, LinuxJacobPanel.OnlineSubmissionNote(submitOnline));
    }

    [Fact]
    public void The_unseen_review_button_targets_the_first_unread_review()
    {
        var entries = new[]
        {
            Entry("devoir-1", seen: true),
            Entry("devoir-2", seen: false),
            Entry("devoir-3", seen: false)
        };

        Assert.Equal("devoir-2", LinuxJacobPanel.FirstUnseenReviewId(entries));
    }

    [Fact]
    public void The_unseen_review_button_stays_empty_without_review()
    {
        Assert.Null(LinuxJacobPanel.FirstUnseenReviewId([]));
        Assert.Null(LinuxJacobPanel.FirstUnseenReviewId([Entry("devoir-1", seen: true)]));
        Assert.Null(LinuxJacobPanel.FirstUnseenReviewId([EntryWithoutReview("devoir-1")]));
    }

    private static HomeworkEntry Entry(string id, bool seen)
    {
        var at = new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
        var review = new StoredReview("result", new ReviewResult([], [], [], "test", at), [], at, null, seen);
        var state = new TaskState { Review = review };
        return new HomeworkEntry(
            new HomeworkItem(id, "Maths", "Exercice", [], null, null, false, false, false),
            state,
            HomeworkStatus.Todo,
            HomeworkGroup.Week,
            20,
            "estimate",
            null);
    }

    private static HomeworkEntry EntryWithoutReview(string id) =>
        new(
            new HomeworkItem(id, "Maths", "Exercice", [], null, null, false, false, false),
            new TaskState(),
            HomeworkStatus.Todo,
            HomeworkGroup.Week,
            20,
            "estimate",
            null);

    [Theory]
    [InlineData(HomeworkStatus.Done, true, " (aussi dans EcoleDirecte)")]
    [InlineData(HomeworkStatus.Done, false, "")]
    [InlineData(HomeworkStatus.Doing, true, "")]
    public void Remote_completion_note_requires_local_and_remote_done(HomeworkStatus status, bool remoteDone, string expected)
    {
        Assert.Equal(expected, LinuxJacobPanel.RemoteDoneNote(status, remoteDone));
    }

    [Theory]
    [InlineData(25, null, "Durée estimée : 25 min")]
    [InlineData(60, "contrôle demain", "Durée estimée : 1 h 00 · contrôle demain")]
    public void Homework_meta_displays_the_shared_duration_and_exam_label(int minutes, string? examLabel, string expected)
    {
        Assert.Equal(expected, LinuxJacobPanel.HomeworkMeta(minutes, examLabel));
    }

    [Theory]
    [InlineData("", "(pas de texte : voir les pièces jointes sur EcoleDirecte)")]
    [InlineData(null, "(pas de texte : voir les pièces jointes sur EcoleDirecte)")]
    [InlineData("Lire le chapitre 3.", "Lire le chapitre 3.")]
    public void Empty_homework_text_uses_the_source_attachment_hint(string? text, string expected)
    {
        Assert.Equal(expected, LinuxJacobPanel.HomeworkTextOrAttachmentHint(text));
    }

    [Fact]
    public void Homework_list_flags_prioritize_running_and_unfinished_review_then_exam()
    {
        Assert.Equal("relecture…", LinuxJacobPanel.HomeworkListFlag(new ReviewUi("running", null, null), HomeworkStatus.Doing, "contrôle demain"));

        var resultWithFix = ReviewResultWith([new ReviewRemark(RemarkKind.Fix, "", "", "", "")]);
        var reviewWithFix = new ReviewUi("result", new StoredReview("result", resultWithFix, [], DateTimeOffset.UtcNow), null);
        Assert.Equal("1 à corriger", LinuxJacobPanel.HomeworkListFlag(reviewWithFix, HomeworkStatus.Doing, "contrôle demain"));

        var readyResult = ReviewResultWith([]);
        var readyReview = new ReviewUi("result", new StoredReview("result", readyResult, [], DateTimeOffset.UtcNow), null);
        Assert.Equal("presque prêt", LinuxJacobPanel.HomeworkListFlag(readyReview, HomeworkStatus.Doing, "contrôle demain"));
        Assert.Equal("contrôle demain", LinuxJacobPanel.HomeworkListFlag(readyReview, HomeworkStatus.Done, "contrôle demain"));
        Assert.Null(LinuxJacobPanel.HomeworkListFlag(null, HomeworkStatus.Todo, null));
    }

    [Theory]
    [InlineData(HomeworkStatus.Todo, false, false, true)]
    [InlineData(HomeworkStatus.Doing, false, false, true)]
    [InlineData(HomeworkStatus.Done, false, false, false)]
    [InlineData(HomeworkStatus.Postponed, true, false, false)]
    [InlineData(HomeworkStatus.Doing, false, true, false)]
    public void Finish_action_is_unavailable_for_done_or_busy_homework(HomeworkStatus status, bool busy, bool chatBusy, bool expected)
    {
        Assert.Equal(expected, LinuxJacobPanel.CanFinishHomework(status, busy, chatBusy));
    }

    [Fact]
    public void Finish_action_requires_a_selected_homework()
    {
        Assert.False(LinuxJacobPanel.CanFinishHomework(null, busy: false, chatBusy: false));
    }

    [Fact]
    public void Empty_chat_shows_the_source_prompt_and_existing_messages_keep_their_tags()
    {
        Assert.Equal("Dis-moi où tu bloques, ou choisis une aide en bas. Je t'aide à le faire toi-même.",
            LinuxJacobPanel.FormatTranscript([]));
        Assert.Equal("Toi : Où commencer ?\n\nJacob regarde : Essaie d'isoler la variable.",
            LinuxJacobPanel.FormatTranscript([
                new JacobChatMessage(true, null, "Où commencer ?"),
                new JacobChatMessage(false, "Jacob regarde", "Essaie d'isoler la variable.")
            ]));
    }

    [Theory]
    [InlineData("homework-2", "homework-1", 500, 300, 180, true)]
    [InlineData("homework-1", "homework-1", 500, 300, 180, true)]
    [InlineData("homework-1", "homework-1", 500, 320, 100, false)]
    public void Transcript_auto_scrolls_only_after_selection_change_or_when_near_bottom(
        string? selectedId, string? lastSelectedId, double extentHeight, double offsetY, double viewportHeight, bool expected)
    {
        Assert.Equal(expected, LinuxJacobPanel.ShouldScrollTranscript(selectedId, lastSelectedId, extentHeight, offsetY, viewportHeight));
    }

    private static ReviewResult ReviewResultWith(IReadOnlyList<ReviewRemark> remarks) =>
        new([], remarks, [], "test", DateTimeOffset.UtcNow);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void Progressive_help_commands_respect_the_self_try_gate(int level, bool tried)
    {
        Assert.Equal(new JacobCommand.Ladder("homework-42", level), LinuxJacobPanel.LadderCommand("homework-42", level, tried));
    }

    [Fact]
    public void Full_correction_requires_a_selected_homework_and_a_confirmed_attempt()
    {
        Assert.Null(LinuxJacobPanel.LadderCommand("homework-42", 3, tried: false));
        Assert.Null(LinuxJacobPanel.LadderCommand(null, 0, tried: false));
        Assert.Null(LinuxJacobPanel.LadderCommand("homework-42", 4, tried: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tried_command_targets_the_selected_homework(bool value)
    {
        Assert.Equal(new JacobCommand.Tried("homework-42", value), LinuxJacobPanel.TriedCommand("homework-42", value));
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData("homework-42", false, true)]
    [InlineData("homework-42", true, false)]
    public void Tried_confirmation_is_shown_only_until_confirmed_for_a_selected_homework(string? selectedId, bool tried, bool expected)
    {
        Assert.Equal(expected, LinuxJacobPanel.ShowTriedConfirmation(selectedId, tried));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("homework-42", true)]
    public void Progressive_help_controls_are_shown_only_with_a_selected_homework(string? selectedId, bool expected)
    {
        Assert.Equal(expected, LinuxJacobPanel.ShowProgressiveHelp(selectedId));
    }

    [Fact]
    public void Added_steps_are_trimmed_and_use_the_source_default_duration()
    {
        Assert.Equal(new JacobCommand.StepAdd("homework-42", "Lire la consigne", 10),
            LinuxJacobPanel.StepAddCommand("homework-42", " Lire la consigne "));
        Assert.Null(LinuxJacobPanel.StepAddCommand(null, "Étape"));
        Assert.Null(LinuxJacobPanel.StepAddCommand("homework-42", "  "));
        Assert.Null(LinuxJacobPanel.StepAddCommand("homework-42", "ab"));
        Assert.Null(LinuxJacobPanel.StepAddCommand("homework-42", new string('a', 81)));
    }

    [Fact]
    public void Removing_a_step_requires_a_selected_task_and_nonnegative_index()
    {
        Assert.Equal(new JacobCommand.StepRemove("homework-42", 2), LinuxJacobPanel.StepRemoveCommand("homework-42", 2));
        Assert.Null(LinuxJacobPanel.StepRemoveCommand(null, 0));
        Assert.Null(LinuxJacobPanel.StepRemoveCommand("homework-42", -1));
    }

    [Fact]
    public void Renaming_a_step_trims_its_label_and_keeps_the_selected_task_and_index()
    {
        Assert.Equal(new JacobCommand.StepRename("homework-42", 2, "Relire la réponse"),
            LinuxJacobPanel.StepRenameCommand("homework-42", 2, " Relire la réponse "));
    }

    [Fact]
    public void Step_rename_rejects_missing_selection_invalid_indices_and_invalid_labels()
    {
        Assert.Null(LinuxJacobPanel.StepRenameCommand(null, 0, "Renommer"));
        Assert.Null(LinuxJacobPanel.StepRenameCommand("homework-42", -1, "Renommer"));
        Assert.Null(LinuxJacobPanel.StepRenameCommand("homework-42", 0, " "));
        Assert.Null(LinuxJacobPanel.StepRenameCommand("homework-42", 0, "ab"));
        Assert.Null(LinuxJacobPanel.StepRenameCommand("homework-42", 0, new string('a', 81)));
    }

    [Fact]
    public void Submit_anyway_targets_the_selected_homework()
    {
        Assert.Equal(new JacobCommand.SubmitAnyway("homework-42"), LinuxJacobPanel.SubmitAnywayCommand("homework-42"));
        Assert.Null(LinuxJacobPanel.SubmitAnywayCommand(null));
        Assert.Null(LinuxJacobPanel.SubmitAnywayCommand("  "));
    }

    [Fact]
    public void Submit_anyway_is_available_after_a_review_result_or_failure_but_not_while_running_or_done()
    {
        Assert.True(LinuxJacobPanel.CanSubmitAnyway("homework-42", new ReviewUi("result", null, null), HomeworkStatus.Doing));
        Assert.True(LinuxJacobPanel.CanSubmitAnyway("homework-42", new ReviewUi("error", null, "Échec"), HomeworkStatus.Doing));
        Assert.False(LinuxJacobPanel.CanSubmitAnyway("homework-42", new ReviewUi("running", null, null), HomeworkStatus.Doing));
        Assert.False(LinuxJacobPanel.CanSubmitAnyway("homework-42", new ReviewUi("result", null, null), HomeworkStatus.Done));
        Assert.False(LinuxJacobPanel.CanSubmitAnyway(null, new ReviewUi("result", null, null), HomeworkStatus.Doing));
        Assert.False(LinuxJacobPanel.CanSubmitAnyway("homework-42", null, HomeworkStatus.Doing));
    }
}
