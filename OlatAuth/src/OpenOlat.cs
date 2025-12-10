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

using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AufBauWerk.Vivendi.OlatAuth;

public record OpenOlatUser
{
    [JsonRequired, JsonPropertyName("key")] public long IdentityKey { get; set; }
    [JsonRequired, JsonPropertyName("externalId")] public string? ExternalId { get; set; }
    [JsonRequired, JsonPropertyName("login")] public string? UserName { get; set; }
    [JsonRequired, JsonPropertyName("firstName")] public string? FirstName { get; set; }
    [JsonRequired, JsonPropertyName("lastName")] public string? LastName { get; set; }
    [JsonRequired, JsonPropertyName("email")] public string? EmailAddress { get; set; }
}

public record OpenOlatManagedUser
{
    [JsonRequired, JsonPropertyName("key")] public long IdentityKey { get; set; }
    [JsonRequired, JsonPropertyName("externalId")] public required string ExternalId { get; set; }
    [JsonRequired, JsonPropertyName("login")] public string? UserName { get; set; }
    [JsonRequired, JsonPropertyName("status")] public int Status { get; set; }
}

public record OpenOlatAuthentication
{
    [JsonRequired, JsonPropertyName("key")] public long? Key { get; set; }
    [JsonRequired, JsonPropertyName("identityKey")] public long IdentityKey { get; set; }
    [JsonRequired, JsonPropertyName("provider")] public required string ProviderName { get; set; }
    [JsonRequired, JsonPropertyName("authUsername")] public required string UserName { get; set; }
    [JsonRequired, JsonPropertyName("credential")] public string? Credential { get; set; }
    [JsonRequired, JsonPropertyName("externalId")] public string? ExternalId { get; set; }
}

public class OpenOlatClient : IDisposable
{
    private readonly HttpClient client;
    private readonly Settings settings;

    public OpenOlatClient(IOptions<Settings> options)
    {
        settings = options.Value;
        client = new(new HttpClientHandler() { Credentials = settings.Credentials }) { BaseAddress = settings.RestApiEndpoint };
        client.DefaultRequestHeaders.Accept.Add(new("application/json"));
    }

    public async Task<bool> DeletePortraitAsync(long identityKey, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await client.DeleteAsync($"users/{identityKey}/portrait", cancellationToken);
        if (response.StatusCode is HttpStatusCode.NotFound) { return false; }
        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task<bool> DeleteUserAsync(long identityKey, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await client.DeleteAsync($"users/{identityKey}", cancellationToken);
        if (response.StatusCode is HttpStatusCode.NotFound) { return false; }
        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task<OpenOlatManagedUser[]> GetManagedUsersAsync(CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await client.GetAsync("users/managed", cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<OpenOlatManagedUser[]>(cancellationToken) ?? [];
    }

    public async Task<OpenOlatUser?> GetUserAsync(string externalId, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await client.GetAsync($"users?externalId={Uri.EscapeDataString(externalId)}", cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<OpenOlatUser[]>(cancellationToken))?.SingleOrDefault();
    }

    public async Task PostAuthenticationAsync(OpenOlatAuthentication authentication, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync($"users/{authentication.IdentityKey}/authentications", authentication, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task PostPortraitAsync(long identityKey, byte[] portrait, CancellationToken cancellationToken)
    {
        using ByteArrayContent imageContent = new(portrait);
        imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        using MultipartFormDataContent postContent = new() { { imageContent, "portrait", "portrait.jpg" } };
        using HttpResponseMessage response = await client.PostAsync($"users/{identityKey}/portrait", postContent, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task PostUserAsync(OpenOlatUser user, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync($"users/{user.IdentityKey}", user, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<long> PutUserAsync(OpenOlatUser user, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await client.PutAsJsonAsync("users", user, cancellationToken);
        response.EnsureSuccessStatusCode();
        string json = await response.Content.ReadAsStringAsync(cancellationToken);
        return JsonDocument.Parse(json).RootElement.GetProperty("key").GetInt64();
    }

    void IDisposable.Dispose()
    {
        GC.SuppressFinalize(this);
        client.Dispose();
    }
}
