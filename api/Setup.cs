using System.ClientModel;
using Microsoft.Extensions.AI;
using OpenAI;

namespace Recheck.Api;

public static class Setup
{
    /// <summary>Works with any model host that speaks the OpenAI format. Without one, checking still works and fixing is off.</summary>
    public static IServiceCollection AddRecheck(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton<IChecker, Checker>();
        if (config["AI:Endpoint"] is { Length: > 0 } endpoint && config["AI:Model"] is { Length: > 0 } model)
        {
            services.AddSingleton(new OpenAIClient(
                new ApiKeyCredential(config["AI:Key"] is { Length: > 0 } key ? key : "none"),
                new() { Endpoint = new(endpoint), NetworkTimeout = TimeSpan.FromMinutes(10) }).GetChatClient(model).AsIChatClient());
            services.AddSingleton<Fixer>();
        }
        return services;
    }
}
