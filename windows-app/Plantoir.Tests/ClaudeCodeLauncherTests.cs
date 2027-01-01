using System;
using System.IO;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Xunit;

namespace Plantoir.Tests;

public class ClaudeCodeLauncherTests
{
    [Fact]
    public void GreetingWithDistinctCourseName()
    {
        string text = ClaudeCodeLauncher.Greeting("ICS3U", "Grade 11 Computer Science");
        Assert.Contains("I'm a teacher working on ICS3U (Grade 11 Computer Science) in Plantoir.", text);
        Assert.Contains("To change the words on a page, edit the page's file yourself, and back up the course before your first edit.", text);
        Assert.Contains("Use the plantoir tools for the backup and for everything else to do with this course.", text);
        Assert.Contains("Start by listing its sections so we both know what's there.", text);
        Assert.Contains("Before you write on a page, ask the plantoir tools for the plantoir-page-authoring guide, and follow it.", text);
        Assert.Contains("Before changing anything, show me in plain words what you will change, using the matching plan tool where there is one, and wait for me to agree.", text);
        Assert.DoesNotContain("\"", text);
        // The whole greeting, the handouts sentence included (#895): the
        // contract's first greetingHandoutsCases text, which names this course.
        var first = ContractLoader.LoadJson("app-rules.json")["outsideAgents"]!["greetingHandoutsCases"]!["cases"]![0]!;
        Assert.Equal("ICS3U", first["course"]!.ToString());
        Assert.Equal("Grade 11 Computer Science", first["courseName"]!.ToString());
        Assert.Equal(first["text"]!.ToString(), text);
    }

    [Fact]
    public void GreetingWithIdenticalCourseName()
    {
        string text = ClaudeCodeLauncher.Greeting("ICS3U", "ICS3U");
        Assert.Contains("I'm a teacher working on ICS3U in Plantoir.", text);
        Assert.DoesNotContain("ICS3U (ICS3U)", text);
    }

    [Fact]
    public void GreetingWithEmptyCourseName()
    {
        string text = ClaudeCodeLauncher.Greeting("ICS3U", "   ");
        Assert.Contains("I'm a teacher working on ICS3U in Plantoir.", text);
        Assert.DoesNotContain("(", text);
    }

    [Fact]
    public void WriteConfigCreatesValidJsonStructure()
    {
        string tempWorkspace = @"C:\Users\teacher\Teaching";
        string courseCode = "ICS3U_TEST";
        string dummyServer = @"C:\Program Files\Plantoir\plantoir-mcp.exe";

        string configPath = ClaudeCodeLauncher.WriteConfig(tempWorkspace, courseCode, dummyServer);
        try
        {
            Assert.True(File.Exists(configPath));
            string json = File.ReadAllText(configPath);
            var parsed = JsonNode.Parse(json);
            Assert.NotNull(parsed);

            var servers = parsed["mcpServers"];
            Assert.NotNull(servers);

            var plantoir = servers["plantoir"];
            Assert.NotNull(plantoir);
            Assert.Equal(dummyServer, plantoir["command"]?.ToString());

            var args = plantoir["args"]?.AsArray();
            Assert.NotNull(args);
            // The folder only (#430, outsideAgents.serverArguments): the
            // course is named in the greeting, never handed to the server.
            Assert.Equal(new[] { "--mcp-stdio", tempWorkspace }, args!.Select(a => a?.ToString()));
            Assert.DoesNotContain(args, a => a?.ToString() == "--course");
            // …and named in the server's ENVIRONMENT, to be held, not locked (fix round ruling 3).
            Assert.Equal(courseCode, plantoir["env"]?[AssistWorkspace.DoorCourseVariable]?.ToString());
            Assert.EndsWith($"mcp-{courseCode}.json", configPath);
        }
        finally
        {
            try { File.Delete(configPath); } catch { }
        }
    }
}
