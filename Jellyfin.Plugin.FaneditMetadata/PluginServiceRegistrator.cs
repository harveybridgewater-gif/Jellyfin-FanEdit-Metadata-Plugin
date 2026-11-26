using Jellyfin.Plugin.FaneditMetadata.Net;
using Jellyfin.Plugin.FaneditMetadata.Providers;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.FaneditMetadata;

/// <summary>Registers the plugin's shared services. Providers are found by Jellyfin itself.</summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<SiteClient>();
        serviceCollection.AddSingleton<FaneditStore>();
        serviceCollection.AddSingleton<FaneditService>();
    }
}
