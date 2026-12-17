using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Octokit;
using Octokit.Internal;

namespace KSP.Retooled.Launcher;

public static class Services
{
    extension(IServiceCollection serviceCollection)
    {
        public IServiceCollection AddCoreServices()
        {
            return serviceCollection.AddGitHubServices();
        }

        private IServiceCollection AddGitHubServices()
        {
            const string GITHUB_CLIENT_NAME = "GitHub";
            serviceCollection.AddHttpClient(GITHUB_CLIENT_NAME, client =>
                              {
                                  client.Timeout = TimeSpan.FromMinutes(30);
                              })
                             .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
                              {
                                  ConnectTimeout = TimeSpan.FromSeconds(15)
                              });

            return serviceCollection.AddSingleton<IGitHubClient>(provider =>
            {
                Version version = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 1);
                ProductHeaderValue header = new($"{nameof(KSP)}.{nameof(Retooled)}", version.ToString(3));
                IHttpMessageHandlerFactory handlerFactory = provider.GetRequiredService<IHttpMessageHandlerFactory>();
                IHttpClient client = new HttpClientAdapter(() => handlerFactory.CreateHandler(GITHUB_CLIENT_NAME));
                IConnection connection = new Connection(header, client);
                return new GitHubClient(connection);
            });
        }
    }
}
