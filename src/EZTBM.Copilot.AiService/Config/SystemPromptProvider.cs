using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EZTBM.Copilot.AiService.Config
{

/// <summary>
/// Loads the base system prompt text (brief 5.3) from Config/SystemPrompt.txt at startup — kept
/// in a plain versioned file per the brief's "keep it in a versioned config file" instruction,
/// rather than inlined in code.
/// </summary>
public class SystemPromptProvider
{
    public string Text { get; }

    public SystemPromptProvider()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Config", "SystemPrompt.txt");
        Text = File.Exists(path)
            ? File.ReadAllText(path)
            : throw new FileNotFoundException($"System prompt file not found at '{path}'. Ensure Config/SystemPrompt.txt is copied to the output directory.");
    }
}
}
