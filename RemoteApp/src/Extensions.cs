/*
 * AufBauWerk Erweiterungen für Vivendi
 * Copyright (C) 2024  Manuel Meitinger
 * 
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 * 
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 * 
 * You should have received a copy of the GNU General Public License
 * along with this program.  If not, see <http://www.gnu.org/licenses/>.
 */

using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;
using System.Net.Http.Json;
using System.Runtime.InteropServices;

namespace AufBauWerk.Vivendi.RemoteApp;

internal static partial class Extensions
{
    public static async Task<(AuthenticationResult Token, bool FromCache)> AcquireTokenAsync(this IPublicClientApplication app, bool useCache, CancellationToken cancellationToken)
    {
        string[] scopes = [$"{Settings.Instance.ApplicationId}/.default"];
        if (useCache)
        {
            IAccount account = (await app.GetAccountsAsync()).FirstOrDefault(PublicClientApplication.OperatingSystemAccount);
            try { return (await app.AcquireTokenSilent(scopes, account).ExecuteAsync(cancellationToken), true); }
            catch (MsalUiRequiredException) { }
        }
        try
        {
            return (await app.AcquireTokenInteractive(scopes).ExecuteAsync(cancellationToken), false);
        }
        catch (MsalClientException ex) when (ex.ErrorCode is MsalError.AuthenticationCanceledError)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    public static async Task<Response> CallEndpointAsync(this IPublicClientApplication app, Request request, CancellationToken cancellationToken = default)
    {
        using HttpClient client = new();
        var auth = await app.AcquireTokenAsync(useCache: true, cancellationToken);
        for (bool isRetry = false; ; isRetry = true)
        {
            using HttpRequestMessage requestMsg = new(HttpMethod.Post, Settings.Instance.EndpointUri);
            requestMsg.Headers.Add("Authorization", auth.Token.CreateAuthorizationHeader());
            requestMsg.Content = JsonContent.Create(request, SerializerContext.Default.Request);
            using HttpResponseMessage responseMsg = await client.SendAsync(requestMsg, cancellationToken);
            if (responseMsg.StatusCode is System.Net.HttpStatusCode.Forbidden && !isRetry && auth.FromCache)
            {
                // NOTE: If the endpoint returns forbidden, the token is valid but the user is not allowed to access Vivendi.
                //       Give the user a chance to provide a different account if the previous attempt originated from cache.
                auth = await app.AcquireTokenAsync(useCache: false, cancellationToken);
                continue;
            }
            try { responseMsg.EnsureSuccessStatusCode(); }
            catch (HttpRequestException ex)
            {
                // include additional text, if any
                if (responseMsg.Content.Headers.ContentType?.MediaType != "text/plain") { throw; }
                string message;
                try { message = await responseMsg.Content.ReadAsStringAsync(cancellationToken); }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch { throw ex; }
                throw new HttpRequestException($"{ex.Message}\n{message}", null, ex.StatusCode);
            }
            return await responseMsg.Content.ReadFromJsonAsync(SerializerContext.Default.Response, cancellationToken) ?? throw new InvalidDataException();
        }
    }

    public static async Task<IPublicClientApplication> EnableTokenCacheAsync(this IPublicClientApplication app)
    {
        StorageCreationProperties properties = new StorageCreationPropertiesBuilder(Settings.Instance.CacheFileName, Settings.Instance.CacheDirectory).Build();
        MsalCacheHelper cache = await MsalCacheHelper.CreateAsync(properties);
        cache.RegisterCache(app.UserTokenCache);
        return app;
    }
}
