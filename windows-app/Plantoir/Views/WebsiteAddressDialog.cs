using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Views;

/// <summary>
/// The dialog a deploy opens when it stops to ask for a Netlify address
/// (#1019, page four's drawings 13 and 15): Use This Address, which waits for
/// an address that can be used, and Stop Deploying, which Escape presses.
/// </summary>
internal static class WebsiteAddressDialog
{
    /// <summary>The dialog, not yet shown, and the field its answer is read from.</summary>
    public static (ContentDialog Dialog, WebsiteAddressField Field) Make(WebsiteAddressQuestion question, XamlRoot root)
    {
        var field = new WebsiteAddressField(question.Holds);
        var content = new StackPanel { Spacing = 12, MaxWidth = 480 };
        content.Children.Add(FormBuilders.DialogExplanation(question.Explanation));
        if (question.Steps.Count > 0) content.Children.Add(CredentialRequestPanel.Steps(question.Steps));
        content.Children.Add(field);

        var dialog = new ContentDialog
        {
            Title = question.Title,
            Content = content,
            PrimaryButtonText = WebsiteAddress.UseButton,
            CloseButtonText = WebsiteAddress.StopButton,
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = root,
        };
        AutomationProperties.SetAutomationId(dialog, "websiteAddressDialog");
        DialogHelp.Give(dialog, DialogHelpPages.ForCredential(question.QuestionId));

        void WaitForAnAddress() => DialogButtons.EnablePrimary(dialog, field.CanBeUsed);
        field.AddressChanged += WaitForAnAddress;
        WaitForAnAddress();
        field.TakeTheKeyboard();
        return (dialog, field);
    }
}
