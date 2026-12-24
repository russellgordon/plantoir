using Plantoir.Core.Assist;

namespace Plantoir.Core.Models;

/// <summary>
/// What another program holds of a course that would turn a press of Deploy
/// away (#828; <c>shared-rules.json</c> → <c>returningToASectionMidDeploy
/// .heldElsewhere</c>). Anything but <see cref="Nothing"/> greys Deploy; which
/// one it is chooses only what the greyed button says.
/// </summary>
public enum DeployHold
{
    Nothing,

    /// <summary>Only the assistant in one of this app's own windows, which works in a process of its own.</summary>
    ThisAppsAssistant,

    /// <summary>Only a copy of the course being saved.</summary>
    ACopyBeingSaved,

    /// <summary>An assistant working from another app, another copy of Plantoir, a scheduled deploy, or a deploy typed at a command line.</summary>
    AnotherProgram,

    /// <summary>The same, by leases that each name the section asked about, so only this section's Deploy is grey (#868).</summary>
    AnotherProgramOnThisSection,
}

/// <summary>Reads a <see cref="DeployHold"/> from the leases other programs hold.</summary>
public static class DeployHolds
{
    /// <summary>
    /// The hold on a course, or on one section of it. Each lease is put to the rule the press itself asks
    /// (<see cref="WorkLease.FirstInTheWay"/>, as a build with no claim), so
    /// Deploy is greyed exactly when a press would be refused.
    /// </summary>
    /// <param name="isThisAppsAssistant">Whether a process is the server of one of this app's assistant windows.</param>
    /// <param name="section">The section whose Deploy it is; null asks about the whole course.</param>
    public static DeployHold Of(string courseCode, IEnumerable<WorkLease.Other> leases, Func<int, bool> isThisAppsAssistant,
                                int? section = null)
    {
        bool thisSection = false;
        bool theAssistant = false;
        bool aCopy = false;
        foreach (WorkLease.Other lease in leases)
        {
            if (WorkLease.FirstInTheWay(WorkLease.Asker.ABuild, courseCode, Environment.ProcessId, claim: null, new[] { lease }, section) is null) continue;
            if (lease.Kind == WorkLease.Copying) aCopy = true;
            else if (isThisAppsAssistant(lease.Pid)) theAssistant = true;
            else if (section is int asked && lease.Names(asked)) thisSection = true;
            // It holds every section, whatever the other leases name.
            else return DeployHold.AnotherProgram;
        }
        if (thisSection) return DeployHold.AnotherProgramOnThisSection;
        if (theAssistant) return DeployHold.ThisAppsAssistant;
        return aCopy ? DeployHold.ACopyBeingSaved : DeployHold.Nothing;
    }
}
