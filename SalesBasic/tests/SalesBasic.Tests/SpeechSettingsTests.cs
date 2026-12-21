using SalesBasic.Core.Options;
using Xunit;

namespace SalesBasic.Tests;

public sealed class SpeechSettingsTests
{
    [Theory]
    [InlineData("east us", "eastus")]
    [InlineData("East US", "eastus")]
    [InlineData("eastus", "eastus")]
    [InlineData("southeast asia", "southeastasia")]
    [InlineData("East-US", "eastus")]
    public void Speech_region_uses_the_azure_region_id(string input, string expected)
    {
        var options = new SalesBasicOptions
        {
            AzureSpeechKey = "speech-key",
            AzureSpeechRegion = input
        };

        Assert.Equal(expected, options.EffectiveSpeechRegion);
        Assert.True(options.HasAzureSpeech);
    }

    [Theory]
    [InlineData("https://ag-internal-ai-foundary.openai.azure.com/openai/v1", "https://ag-internal-ai-foundary.openai.azure.com")]
    [InlineData("https://ag-internal-ai-foundary.openai.azure.com/openai/v1/", "https://ag-internal-ai-foundary.openai.azure.com")]
    [InlineData("https://senpai-openai.openai.azure.com/", "https://senpai-openai.openai.azure.com")]
    [InlineData("https://ag-internal-ai-foundary.services.ai.azure.com/", "https://ag-internal-ai-foundary.services.ai.azure.com")]
    public void Foundry_endpoint_drops_the_openai_v1_suffix(string input, string expected)
    {
        var options = new SalesBasicOptions { AzureOpenAiEndpoint = input };

        Assert.Equal(expected, options.EffectiveOpenAiEndpoint);
    }
}
