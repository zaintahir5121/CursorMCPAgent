using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Core.Abstractions;

/// <summary>Live Salesforce/Planview settings from appsettings.json / environment (optional App_Data overlay for tests).</summary>
public interface IIntegrationSettings
{
    SalesBasicOptions Current { get; }
    IntegrationSettingsPublicView GetPublicView();
    Task SaveAsync(IntegrationSettingsDto patch, CancellationToken ct = default);
}
