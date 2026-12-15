using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Core.Abstractions;

/// <summary>Live Salesforce/Planview settings from App Secrets + Settings UI overlay.</summary>
public interface IIntegrationSettings
{
    SalesBasicOptions Current { get; }
    IntegrationSettingsPublicView GetPublicView();
    Task SaveAsync(IntegrationSettingsDto patch, CancellationToken ct = default);
}
