using MiniAiAgent.Models;
using MiniAiAgent.Tools;

namespace MiniAiAgent.Agent;

public class AiAgent
{
    private readonly FileTool _fileTool;
    private readonly string _projectDirectory;
    private readonly OllamaBrain _brain;
    private readonly List<ChatMessage> _conversationHistory = new();
    private readonly GitTool _gitTool;

    public AiAgent(string projectDirectory)
    {
        _fileTool = new FileTool();
        _projectDirectory = projectDirectory;
        _gitTool = new GitTool(projectDirectory);
        _brain = new OllamaBrain();

        _conversationHistory.Add(new ChatMessage("system", OllamaBrain.SystemPrompt));
    }

    public async Task RunAsync()
    {
        Console.WriteLine("Mini AI Agent is running with Memory. Type 'exit' to quit.");

        while (true)
        {
            Console.Write("\nwhat do you want to do?  --> ");
            var input = Console.ReadLine();

            if (string.IsNullOrWhiteSpace(input))
                continue;

            if (input.Equals("exit", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Exiting AI Agent...");
                break;
            }

            await HandleRequestAsync(input);
        }
    }

    private async Task HandleRequestAsync(string input)
    {
        _conversationHistory.Add(new ChatMessage("user", input));
        Console.WriteLine("\n[Qwen3 Thinking... (Memory active)]");

        var (toolCall, responseText) = await _brain.DecideAsync(_conversationHistory);

        if (toolCall == null)
        {
            
            _conversationHistory.Add(new ChatMessage("assistant", responseText));
            return;
        }

        Console.WriteLine($"\n[Agent Decision]: The model selected the tool -> {toolCall.ToolName}");
        string toolResultData = string.Empty;

        if (toolCall.ToolName == "ListFiles")
        {
            Console.WriteLine("Files are being scanned...\n");
            var files = _fileTool.ListFiles(_projectDirectory);
            toolResultData = string.Join("\n", files);
        }
        else if (toolCall.ToolName == "ReadFile")
        {
            if (!toolCall.Arguments.TryGetValue("fileName", out var fileName) || string.IsNullOrWhiteSpace(fileName))
            {
                // Geef de fout terug aan het model zodat het zichzelf kan corrigeren
                toolResultData = "ERROR: Je hebt geen bestandsnaam opgegeven. Vraag de gebruiker om de juiste bestandsnaam of gebruik ListFiles.";
            }
            else
            {
                // Beveiligingscontrole: voorkom dat het model buiten de projectmap leest (Path Traversal)
                var fullProjectPath = Path.GetFullPath(_projectDirectory);
                var requestedPath = Path.GetFullPath(Path.Combine(_projectDirectory, fileName));

                if (!requestedPath.StartsWith(fullProjectPath, StringComparison.OrdinalIgnoreCase))
                {
                    toolResultData = "ERROR: Toegang geweigerd. Je mag alleen bestanden binnen de projectmap lezen.";
                }
                else if (!File.Exists(requestedPath))
                {
                    // Bestand bestaat niet: stuur een duidelijke foutmelding terug naar de LLM
                    Console.WriteLine($"[Fout]: Bestand '{fileName}' niet gevonden. Fout wordt teruggestuurd naar het model...");
                    toolResultData = $"ERROR: Het bestand '{fileName}' bestaat niet in de projectmap. Controleer de naam of stel voor om ListFiles te gebruiken.";
                }
                else
                {
                    Console.WriteLine($"Bestand gelezen: {fileName}");
                    toolResultData = _fileTool.ReadFile(requestedPath);
                }
            }
        }
        else if (toolCall.ToolName == "WriteFile")
        {
            if (!toolCall.Arguments.TryGetValue("fileName", out var fileName) ||
                !toolCall.Arguments.TryGetValue("content", out var content) ||
                string.IsNullOrWhiteSpace(fileName))
            {
                toolResultData = "ERROR: Bestandsnaam of inhoud ontbreekt voor WriteFile.";
            }
            else
            {
                // Beveiligingscontrole: voorkom schrijven buiten de projectmap
                var fullProjectPath = Path.GetFullPath(_projectDirectory);
                var requestedPath = Path.GetFullPath(Path.Combine(_projectDirectory, fileName));

                if (!requestedPath.StartsWith(fullProjectPath, StringComparison.OrdinalIgnoreCase))
                {
                    toolResultData = "ERROR: Toegang geweigerd. Je mag alleen bestanden binnen de projectmap aanmaken of wijzigen.";
                }
                else
                {
                    // Human-in-the-Loop (HITL): vraag expliciete goedkeuring aan de gebruiker
                    Console.WriteLine("\n--- [HUMAN-IN-THE-LOOP GOEDKEURING] ---");
                    Console.WriteLine($"Bestand : {fileName}");
                    Console.WriteLine($"Inhoud  :\n{content}");
                    Console.WriteLine("---------------------------------------");
                    Console.Write("Wil je dit bestand opslaan? (Y/N): ");

                    var approval = Console.ReadLine()?.Trim();

                    if (string.Equals(approval, "Y", StringComparison.OrdinalIgnoreCase))
                    {
                        _fileTool.WriteFile(requestedPath, content);
                        Console.WriteLine($"[Goedgekeurd]: Bestand '{fileName}' is opgeslagen.");
                        toolResultData = $"SUCCESS: Het bestand '{fileName}' is goedgekeurd door de gebruiker en succesvol opgeslagen.";
                    }
                    else
                    {
                        Console.WriteLine("[Geweigerd]: Schrijfactie geannuleerd door de gebruiker.");
                        toolResultData = $"REJECTED: De gebruiker heeft het opslaan van '{fileName}' geweigerd.";
                    }
                }
            }
        }
        else if (toolCall.ToolName == "GitStatus")
        {
            Console.WriteLine("Git status wordt gecontroleerd...");
            toolResultData = _gitTool.GetStatus();
        }
        else if (toolCall.ToolName == "GitDiff")
        {
            Console.WriteLine("Git diff (codewijzigingen) wordt opgehaald...");
            toolResultData = _gitTool.GetDiff();
        }
        else if (toolCall.ToolName == "GitCommit")
        {
            if (!toolCall.Arguments.TryGetValue("message", out var commitMessage) || string.IsNullOrWhiteSpace(commitMessage))
            {
                toolResultData = "ERROR: Geen commitbericht opgegeven voor GitCommit.";
            }
            else
            {
                // Human-in-the-Loop (HITL): vraag expliciete goedkeuring vóór git add & commit
                Console.WriteLine("\n--- [HUMAN-IN-THE-LOOP GIT GOEDKEURING] ---");
                Console.WriteLine($"Actie   : git add . && git commit");
                Console.WriteLine($"Bericht : {commitMessage}");
                Console.WriteLine("-------------------------------------------");
                Console.Write("Wil je deze wijzigingen nu committen? (Y/N): ");

                var approval = Console.ReadLine()?.Trim();

                if (string.Equals(approval, "Y", StringComparison.OrdinalIgnoreCase))
                {
                    var result = _gitTool.StageAndCommit(commitMessage);
                    if (result.StartsWith("ERROR:"))
                    {
                        Console.WriteLine($"[Git Fout]: {result}");
                        toolResultData = result;
                    }
                    else
                    {
                        Console.WriteLine($"[Gecommit]: {result}");
                        toolResultData = $"SUCCESS: Wijzigingen zijn succesvol gecommit met bericht: '{commitMessage}'.";
                    }
                }
                else
                {
                    Console.WriteLine("[Geweigerd]: Git commit geannuleerd door de gebruiker.");
                    toolResultData = "REJECTED: De gebruiker heeft de Git commit geweigerd.";
                }
            }
        }

        var observationMessage = $"Tool '{toolCall.ToolName}' returned:\n{toolResultData}\nNow answer the user's question based on this.";
        _conversationHistory.Add(new ChatMessage("user", observationMessage));

        // --- HERE IS THE AGENT LOOP (REACT) STEP ---
        // We are sending the obtained data back to Qwen3 to get the final explanation!

        Console.WriteLine("\n[Qwen3 Analysing the data and preparing a response...]");
        var finalAnswer = await _brain.ThinkWithHistoryAsync(_conversationHistory);


        _conversationHistory.Add(new ChatMessage("assistant", finalAnswer));
    }
}