// SPDX-License-Identifier: GPL-3.0-only
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Windows.Security.Credentials;
using Windows.Storage;

namespace Open_Stream.Services;

internal sealed class DownloadServerClient
{
    // Never forward the API credential to a redirect target.
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(15) };
    private const string Key = "OpenStream.Downloads";
    public string Address => ApplicationData.Current.LocalSettings.Values[Key] as string ?? "";
    public void Save(string address, string token)
    {
        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.UserInfo != "" || uri.PathAndQuery != "/" || uri.Fragment != "" || token.Trim().Length < 32)
            throw new ArgumentException("Enter an HTTPS server origin and a token of at least 32 characters.");
        var vault = new PasswordVault();
        vault.Add(new PasswordCredential(Key, uri.Authority, token.Trim()));
        ApplicationData.Current.LocalSettings.Values[Key] = uri.GetLeftPart(UriPartial.Authority);
    }

    public async Task<JsonElement> Send(string path, string? body, CancellationToken ct)
    {
        var origin = new Uri(Address);
        var credential = new PasswordVault().Retrieve(Key, origin.Authority);
        credential.RetrievePassword();
        using var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, new Uri(origin, path));
        request.Headers.Authorization = new("Bearer", credential.Password);
        if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await Http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return json.RootElement.Clone();
    }
}
