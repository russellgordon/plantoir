using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Views;

/// <summary>
/// The dialog a section's first deploy opens before anything starts (#1019,
/// page four's drawing 13; ruling 318.1 for the last name alone): Deploy, which
/// waits until every box can be used, and Cancel, which Escape presses.
/// </summary>
internal static class WebsiteAddressAtDeployDialog
{
    /// <summary>The dialog, not yet shown, and what gives the answers once Deploy is pressed.</summary>
    public static (ContentDialog Dialog, Func<HeldAnswers> Given) Make(WebsiteAddressAtDeploy asks, string course, int section)
    {
        string number = section.ToString();
        var content = new StackPanel { Spacing = 12, MaxWidth = 480 };
        content.Children.Add(FormBuilders.DialogExplanation(
            asks.Address ? WebsiteAddress.ChooseExplanation(course, number) : WebsiteAddress.LastNameOnlyExplanation));

        TextBox? lastName = null;
        if (asks.LastName)
        {
            lastName = new TextBox { IsSpellCheckEnabled = false };
            AutomationProperties.SetName(lastName, WebsiteAddress.LastNameLabel);
            AutomationProperties.SetAutomationId(lastName, "websiteLastNameField");
            var column = new StackPanel { Spacing = 4 };
            column.Children.Add(new TextBlock { Text = WebsiteAddress.LastNameLabel });
            column.Children.Add(lastName);
            column.Children.Add(FormBuilders.ExampleCaption(WebsiteAddress.LastNameNote));
            content.Children.Add(column);
        }

        var offered = new OfferedAddress(course, number, DateTime.Now.Year, asks.SavedLastName);
        WebsiteAddressField? address = null;
        if (asks.Address)
        {
            address = new WebsiteAddressField(offered.Offered);
            content.Children.Add(address);
        }

        var dialog = new ContentDialog
        {
            Title = asks.Address ? WebsiteAddress.ChooseTitle(number) : WebsiteAddress.LastNameOnlyTitle,
            Content = content,
            PrimaryButtonText = WebsiteAddress.DeployButton,
            CloseButtonText = WebsiteAddress.CancelButton,
            DefaultButton = ContentDialogButton.Primary,
        };
        AutomationProperties.SetAutomationId(dialog, "websiteAddressAtDeployDialog");
        DialogHelp.Give(dialog, DialogHelpPages.ForCredential(asks.Address ? ScriptQuestion.SiteName : ScriptQuestion.TeacherSurname));

        void WaitForTheBoxes() => DialogButtons.EnablePrimary(dialog,
            (lastName is null || WebsiteAddress.LastNameCanBeUsed(lastName.Text)) && (address is null || address.CanBeUsed));

        if (address is not null)
        {
            address.AddressChanged += () =>
            {
                offered.TheBoxHolds(address.Address);
                WaitForTheBoxes();
            };
        }
        if (lastName is not null)
        {
            lastName.TextChanged += (_, _) =>
            {
                if (address is not null && offered.Following(lastName.Text) is { } follows) address.Address = follows;
                WaitForTheBoxes();
            };
            lastName.Loaded += (_, _) => lastName.Focus(FocusState.Programmatic);
        }
        else
        {
            address?.TakeTheKeyboard();
        }
        WaitForTheBoxes();

        return (dialog, Given);

        HeldAnswers Given()
        {
            var given = new HeldAnswers();
            if (lastName is not null) given.Hold(ScriptQuestion.TeacherSurname, lastName.Text.Trim());
            if (address is not null) given.Hold(ScriptQuestion.SiteName, address.Address);
            return given;
        }
    }
}
