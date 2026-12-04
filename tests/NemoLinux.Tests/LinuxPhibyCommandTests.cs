using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxPhibyCommandTests
{
    [Theory]
    [InlineData("/corrige", "/corrige", "Corrige mon travail (le fichier que j'ai ouvert, ou ce que tu vois à l'écran) : dis-moi ce qui est juste, ce qui est faux et pourquoi, sans tout réécrire.")]
    [InlineData("  /CORRIGE  explique la question  ", "/corrige explique la question", "Corrige mon travail (le fichier que j'ai ouvert, ou ce que tu vois à l'écran) : dis-moi ce qui est juste, ce qui est faux et pourquoi, sans tout réécrire. explique la question")]
    public void Correction_command_dispatches_source_text_and_prompt(string input, string expectedDisplay, string expectedPrompt)
    {
        var command = Assert.IsType<LinuxPhibyPanel.PhibyCommand>(LinuxPhibyPanel.ParseSlashCommand(input));

        Assert.Equal(expectedDisplay, command.DisplayText);
        Assert.Equal(expectedPrompt, command.Prompt);
        Assert.True(command.RequiresContext);
    }

    [Theory]
    [InlineData("/indice", "/indice", "Donne-moi un indice pour avancer, sans me donner la réponse.", false)]
    [InlineData("/ETAPES", "/etapes", "Aide-moi étape par étape : pose-moi la première question utile.", false)]
    [InlineData("/etapes", "/etapes", "Aide-moi étape par étape : pose-moi la première question utile.", false)]
    [InlineData("/reponse", "/reponse", "Je force : donne-moi directement la réponse à ma dernière question, complète, puis la méthode en deux lignes.", false)]
    [InlineData("/etapes montre la première étape", "/etapes montre la première étape", "Aide-moi étape par étape : pose-moi la première question utile. montre la première étape", false)]
    [InlineData("/reponse détaille", "/reponse détaille", "Je force : donne-moi directement la réponse à ma dernière question, complète, puis la méthode en deux lignes.", false)]
    public void Quick_slash_commands_use_the_source_display_and_prompt(string input, string expectedDisplay, string expectedPrompt, bool requiresContext)
    {
        var command = Assert.IsType<LinuxPhibyPanel.PhibyCommand>(LinuxPhibyPanel.ParseSlashCommand(input));

        Assert.Equal(expectedDisplay, command.DisplayText);
        Assert.Equal(expectedPrompt, command.Prompt);
        Assert.Equal(requiresContext, command.RequiresContext);
    }

    [Theory]
    [InlineData("/nouveau")]
    [InlineData("/nouveau ignorer les arguments")]
    public void New_conversation_command_dispatches_action_without_sending_a_prompt(string input)
    {
        var command = Assert.IsType<LinuxPhibyPanel.PhibyCommand>(LinuxPhibyPanel.ParseSlashCommand(input));

        Assert.Equal("new", command.Action);
        Assert.Equal("", command.Prompt);
        Assert.False(command.RequiresContext);
    }

    [Fact]
    public void Professor_command_opens_the_subject_picker_without_needing_context()
    {
        var command = Assert.IsType<LinuxPhibyPanel.PhibyCommand>(LinuxPhibyPanel.ParseSlashCommand("/prof"));

        Assert.Equal("prof", command.Action);
        Assert.Equal("", command.Prompt);
        Assert.False(command.RequiresContext);
    }

    [Theory]
    [InlineData("/", "indice,etapes,corrige,teste-moi,reponse,prof,nouveau")]
    [InlineData("/COR", "corrige")]
    [InlineData("/etapes après", "etapes")]
    [InlineData("question normale", "")]
    [InlineData("/commande-inconnue", "")]
    public void Slash_suggestions_filter_supported_commands_by_typed_prefix(string input, string expectedNames)
    {
        var matches = LinuxPhibyPanel.SlashMatches(input);

        var expected = expectedNames.Length == 0 ? Array.Empty<string>() : expectedNames.Split(',');
        Assert.Equal(expected, matches.Select(match => match.Name));
    }

    [Theory]
    [InlineData("corrige")]
    [InlineData("/corriger")]
    [InlineData("/corrigeur")]
    [InlineData("/inconnu")]
    public void Non_matching_input_is_not_dispatched_as_correction(string input)
    {
        Assert.Null(LinuxPhibyPanel.ParseSlashCommand(input));
    }

    [Theory]
    [InlineData("/teste-moi", "/teste-moi", "")]
    [InlineData("  /TESTE-MOI  fractions et équations  ", "/teste-moi fractions et équations", "fractions et équations")]
    public void Test_command_starts_a_qcm_test_with_the_typed_topic(string input, string expectedDisplay, string expectedTopic)
    {
        var command = Assert.IsType<LinuxPhibyPanel.PhibyCommand>(LinuxPhibyPanel.ParseSlashCommand(input));

        Assert.Equal(expectedDisplay, command.DisplayText);
        Assert.Equal(expectedTopic, command.Prompt);
        Assert.Equal("test", command.Action);
        Assert.False(command.RequiresContext);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void Correction_requires_a_chosen_document_or_explicit_screen_permission(bool documentAvailable, bool screenAllowed, bool expected)
    {
        Assert.Equal(expected, LinuxPhibyPanel.HasCorrectionContext(documentAvailable, screenAllowed));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("  Mathématiques  ", "\nMATIÈRE CHOISIE PAR L'ÉLÈVE : Mathématiques — c'est le prof de cette matière qui répond.")]
    public void Selected_subject_is_added_to_the_teacher_prompt(string? subject, string expected)
    {
        Assert.Equal(expected, LinuxPhibyPanel.SubjectDirective(subject));
    }
}
