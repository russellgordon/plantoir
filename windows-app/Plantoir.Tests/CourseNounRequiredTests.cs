using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #990 review 3, low 3: the course's noun has no default on the in-app
/// assistant or the runner, so a site that builds either must name it, and a
/// club is never told "the Section or Classes menu" by a site that forgot.
/// The compiler enforces it (CS9035 at every site that leaves it out); this
/// pins that the property stays required. MUST FAIL with the
/// <c>= ClassNoun.Class</c> default put back in place of <c>required</c>.
/// </summary>
public class CourseNounRequiredTests
{
    [Theory]
    [InlineData(typeof(AssistAgent))]
    [InlineData(typeof(AssistToolRunner))]
    public void TheCourseNounMustBeNamedWhereverOneIsBuilt(Type type)
    {
        var property = type.GetProperty("CourseNoun", BindingFlags.Public | BindingFlags.Instance)!;
        Assert.NotNull(property.GetCustomAttribute<RequiredMemberAttribute>());
    }

    /// <summary>
    /// #1041: what a conversation starts with in a club ends with the
    /// contract's line that a class is called a meeting, and nothing is added in
    /// a course whose pages are classes (the mac's
    /// <c>testTheConversationAndItsWarmUpAreBothToldTheNoun</c>). Read from a
    /// constructed agent's opening messages, the ones both the first turn and
    /// the warm-up send: the noun arrives after the constructor has run.
    /// </summary>
    [Fact]
    public void AClubsConversationIsToldToSayMeetingAndAClassCoursesIsUnchanged()
    {
        string line = ContractLoader.LoadJson("assist-wording.json")["wording"]!["instructionsSayMeeting"]!.ToString();

        string ordinary = OpeningInstructions(ClassNoun.Class);
        Assert.DoesNotContain("meeting", ordinary);
        Assert.Equal(ordinary + "\n" + line, OpeningInstructions(ClassNoun.Meeting));
    }

    private static string OpeningInstructions(ClassNoun noun)
    {
        var agent = new AssistAgent(new ScriptModel(), new CannedTools(), new JsonArray(), "ICS3U", 1) { CourseNoun = noun };
        JsonArray opening = agent.PrimingMessages();
        Assert.Equal("system", opening[0]!["role"]!.ToString());
        Assert.Single(opening, message => message!["role"]!.ToString() == "system");
        return opening[0]!["content"]!.ToString();
    }
}
