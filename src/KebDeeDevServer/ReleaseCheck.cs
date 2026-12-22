using System.Net;
using System.Text.Json;

namespace KebDeeDevServer;

internal static class ReleaseCheck
{
    internal const string Current="0.5.0";
    internal const string ReleasesUrl="https://github.com/ronayuth/KebDeeDevServer/releases";
    internal static async Task<(Version? Latest,bool Available)> Check()
    {
        using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}) {Timeout=TimeSpan.FromSeconds(12)};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("KebDeeDevServer/"+Current);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var response=await http.GetAsync("https://api.github.com/repos/ronayuth/KebDeeDevServer/releases/latest");
        if(response.StatusCode==HttpStatusCode.NotFound) return (null,false);
        response.EnsureSuccessStatusCode();
        using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        string tag=json.RootElement.GetProperty("tag_name").GetString()??"";
        if(!Version.TryParse(tag.TrimStart('v','V'),out var latest))
            throw new InvalidOperationException("Latest release tag is not a supported numeric version.");
        return (latest,latest>Version.Parse(Current));
    }
}
