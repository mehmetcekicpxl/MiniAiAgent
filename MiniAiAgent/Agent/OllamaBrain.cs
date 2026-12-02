using OllamaSharp;
using MiniAiAgent.Models;
using System.Text;

namespace MiniAiAgent.Agent;

public class OllamaBrain
{
    private readonly OllamaApiClient _ollama;

    // Strenge systeeminstructies inclusief WriteFile tool
    public const string SystemPrompt =
        "You are an AI assistant in a C# project.\n" +
        "You have access to six tools:\n" +
        "1. 'ListFiles': To list all files in the project.\n" +
        "2. 'ReadFile': To read the content of a specific file.\n" +
        "3. 'WriteFile': To create or overwrite a file with specific content.\n" +
        "4. 'GitStatus': To check which files are modified, added, or untracked in Git.\n" +
        "5. 'GitDiff': To inspect the exact code changes (diff) in Git and help write commit messages.\n" +
        "6. 'GitCommit': To stage and commit changes with a commit message (requires user approval).\n\n" +
        "STRICT RULES:\n" +
        "- NEVER guess if a file exists or not. ALWAYS use ReadFile to check it.\n" +
        "- If the user asks to read, check, or open ANY file, respond ONLY with:\n" +
        "TOOL: ReadFile | fileName: <filename>\n" +
        "- If the user wants to list or see project files, respond ONLY with:\n" +
        "TOOL: ListFiles\n" +
        "- If the user asks to create, write, or save a file, respond ONLY with:\n" +
        "TOOL: WriteFile | fileName: <filename> | content: <file_content>\n" +
        "- If the user asks about git status, modified files, or repository state, respond ONLY with:\n" +
        "TOOL: GitStatus\n" +
        "- If the user asks about git diff, code changes, or wants a commit message suggestion based on changes, respond ONLY with:\n" +
        "TOOL: GitDiff\n" +
        "- If the user explicitly asks to commit changes with a message, respond ONLY with:\n" +
        "TOOL: GitCommit | message: <commit_message>\n" +
        "- NEVER output your internal thinking, English analysis, or LaTeX formatting (like \\boxed).\n" +
        "- For normal conversation or after receiving tool results, answer concisely in the user's language.";

    public OllamaBrain()
    {
        var uri = new Uri("http://localhost:11434");
        _ollama = new OllamaApiClient(uri, "qwen3:4b");
    }

    public async Task<string> ThinkWithHistoryAsync(List<ChatMessage> history)
    {
        var stringBuilder = new StringBuilder();
        var promptBuilder = new StringBuilder();

        // 1. Prevent C# from automatically adding \r\n and use plain \n (Unix style) instead.
        foreach (var msg in history)
        {
            if (msg.Role == "system")
                promptBuilder.Append($"{msg.Content}\n\n");
            else if (msg.Role == "user")
                promptBuilder.Append($"User: {msg.Content}\n");
            else if (msg.Role == "assistant")
                promptBuilder.Append($"Assistant: {msg.Content}\n");
        }
        promptBuilder.Append("Assistant: "); // Tell the model "Start writing from here"

        // 2. DEFENSIVE PROGRAMMING: Infinite whitespace (Hallucination) breaker
        int emptyTokenCount = 0;

        await foreach (var response in _ollama.GenerateAsync(promptBuilder.ToString()))
        {
            if (response != null && !string.IsNullOrEmpty(response.Response))
            {
                // If the model produces only invisible characters (whitespace/newline) consecutively, increment the counter
                if (string.IsNullOrWhiteSpace(response.Response))
                {
                    emptyTokenCount++;
                    // If the model produces only whitespace 10 times in a row, break the loop to prevent locking
                    if (emptyTokenCount > 10) break;
                }
                else
                {
                    emptyTokenCount = 0; // Reset the counter when a meaningful word is produced
                }

                Console.Write(response.Response); // Display the word on the screen instantly
                stringBuilder.Append(response.Response);
            }
        }
        Console.WriteLine();
        return stringBuilder.ToString().Trim();
    }
    public async Task<(ToolCall? toolCall, string responseText)> DecideAsync(List<ChatMessage> history)
    {
        var rawResponse = await ThinkWithHistoryAsync(history);

        if (rawResponse.StartsWith("TOOL: ListFiles", StringComparison.OrdinalIgnoreCase))
        {
            return (new ToolCall { ToolName = "ListFiles" }, rawResponse);
        }

        if (rawResponse.StartsWith("TOOL: ReadFile", StringComparison.OrdinalIgnoreCase))
        {
            var call = new ToolCall { ToolName = "ReadFile" };
            if (rawResponse.Contains("fileName:"))
            {
                var parts = rawResponse.Split("fileName:", StringSplitOptions.TrimEntries);
                if (parts.Length > 1)
                {
                    call.Arguments["fileName"] = parts[1].Trim();
                }
            }
            return (call, rawResponse);
        }

        // Verwerk de WriteFile tool-aanroep met bestandsnaam en inhoud
        if (rawResponse.StartsWith("TOOL: WriteFile", StringComparison.OrdinalIgnoreCase))
        {
            var call = new ToolCall { ToolName = "WriteFile" };

            if (rawResponse.Contains("fileName:") && rawResponse.Contains("content:"))
            {
                var afterFileName = rawResponse.Split("fileName:", 2)[1];
                var parts = afterFileName.Split("| content:", 2, StringSplitOptions.TrimEntries);

                if (parts.Length == 2)
                {
                    call.Arguments["fileName"] = parts[0].Trim();
                    call.Arguments["content"] = parts[1].Trim();
                }
            }

            return (call, rawResponse);
        }

        // Verwerk de GitStatus tool-aanroep
        if (rawResponse.StartsWith("TOOL: GitStatus", StringComparison.OrdinalIgnoreCase))
        {
            return (new ToolCall { ToolName = "GitStatus" }, rawResponse);
        }

        // Verwerk de GitDiff tool-aanroep
        if (rawResponse.StartsWith("TOOL: GitDiff", StringComparison.OrdinalIgnoreCase))
        {
            return (new ToolCall { ToolName = "GitDiff" }, rawResponse);
        }
        // Verwerk de GitCommit tool-aanroep met commitbericht
        if (rawResponse.StartsWith("TOOL: GitCommit", StringComparison.OrdinalIgnoreCase))
        {
            var call = new ToolCall { ToolName = "GitCommit" };
            if (rawResponse.Contains("message:"))
            {
                var parts = rawResponse.Split("message:", 2, StringSplitOptions.TrimEntries);
                if (parts.Length > 1)
                {
                    call.Arguments["message"] = parts[1].Trim().Trim('"');
                }
            }
            return (call, rawResponse);
        }

        return (null, rawResponse);
    }
}