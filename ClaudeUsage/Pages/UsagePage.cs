using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ClaudeUsage.Pages;

internal sealed class UsagePage : ContentPage
{
    private readonly UsageClient _client;
    private readonly UsageSettings _settings;

    public UsagePage(UsageClient client, UsageSettings settings)
    {
        _client = client;
        _settings = settings;
        Id = "claudeusage.page.usage";
        Name = "Claude Usage";
        Title = "Claude usage stats";
        Icon = IconHelpers.FromRelativePath("Assets\\icons\\claude-filled.svg");
        // Refresh lives in the host's command bar: a card in the page body costs height the host window does not have
        Commands =
        [
            new CommandContextItem(new AnonymousCommand(RefreshNow)
            {
                Name = "Refresh",
                Icon = new IconInfo(""),
                Result = CommandResult.KeepOpen(),
            }),
        ];
    }

    public override IContent[] GetContent()
    {
        UsageResult result;
        try
        {
            result = _client.GetAsync(force: false).Result;
        }
        catch
        {
            result = new UsageResult(UsageFailureReason.ParseError);
        }

        // The layout is read on every open, so a changed setting applies without a restart
        string template;
        try
        {
            template = UsageCard.Build(result, _settings.Layout);
        }
        catch (Exception ex)
        {
            DebugLog.WriteLine($"UsagePage: card build failed: {ex}");
            return [new MarkdownContent(UsageCard.DescribeFailure(result))];
        }

        return [new FormContent { TemplateJson = template, DataJson = "{}" }];
    }

    // Fetch in the background so the command returns immediately; the host re-calls GetContent afterwards
    private void RefreshNow() => _ = Task.Run(async () =>
    {
        try
        {
            await _client.GetAsync(force: true);
        }
        catch { /* GetContent reports the failure */ }
        RaiseItemsChanged(0);
    });
}
