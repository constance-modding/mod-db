using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace DbBuilder;

internal sealed class GitHubApiLimitException : Exception
{
    public GitHubApiLimitException(string message)
        : base(message)
    {
    }
}

internal sealed class GitHubClient
{
    private const string ApiBase = "https://api.github.com";
    private const int PageSize = 100;
    private const int MaxRateLimitDelaySeconds = 60;

    private readonly HttpClient _http;
    private bool _rateLimited;

    public GitHubClient(HttpClient http, string? token)
    {
        _http = http;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("constance-modding/mod-db-dbbuilder");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        _http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        if (!string.IsNullOrWhiteSpace(token))
        {
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }

    public async Task<List<GitHubRelease>> ListReleasesAsync(string repo, CancellationToken cancellationToken)
    {
        var releases = new List<GitHubRelease>();
        string? url = $"{ApiBase}/repos/{repo}/releases?per_page={PageSize}&page=1";

        while (url is not null)
        {
            using HttpResponseMessage response = await SendAsync(url, cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return releases;
            }

            response.EnsureSuccessStatusCode();

            List<GitHubRelease>? batch = await ReadAsync<List<GitHubRelease>>(response, cancellationToken);
            if (batch is not null)
            {
                releases.AddRange(batch);
            }

            url = GetNextPageUrl(response);
        }

        return releases;
    }

    public async Task<Dictionary<string, string>> ListTagCommitsAsync(string repo, CancellationToken cancellationToken)
    {
        var commits = new Dictionary<string, string>(StringComparer.Ordinal);
        string? url = $"{ApiBase}/repos/{repo}/tags?per_page={PageSize}&page=1";

        while (url is not null)
        {
            using HttpResponseMessage response = await SendAsync(url, cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return commits;
            }

            response.EnsureSuccessStatusCode();

            List<GitHubTag>? batch = await ReadAsync<List<GitHubTag>>(response, cancellationToken);
            foreach (GitHubTag tag in batch ?? [])
            {
                commits[tag.Name] = tag.Commit.Sha;
            }

            url = GetNextPageUrl(response);
        }

        return commits;
    }

    public async Task<bool> RepoExistsAsync(string repo, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await SendAsync($"{ApiBase}/repos/{repo}", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();
        return true;
    }

    private async Task<HttpResponseMessage> SendAsync(string url, CancellationToken cancellationToken)
    {
        if (_rateLimited)
        {
            throw new GitHubApiLimitException(
                "GitHub API rate limit already hit this run; skipping the remaining API calls.");
        }

        HttpResponseMessage response = await _http.GetAsync(url, cancellationToken);

        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
        {
            TimeSpan delay = GetRateLimitDelay(response);
            if (delay > TimeSpan.Zero)
            {
                response.Dispose();
                await Task.Delay(delay, cancellationToken);

                HttpResponseMessage retry = await _http.GetAsync(url, cancellationToken);
                if (retry.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                {
                    retry.Dispose();
                    _rateLimited = true;
                    throw new GitHubApiLimitException(
                        $"GitHub API rate limit reached ({(int)retry.StatusCode} on {url}).");
                }

                return retry;
            }
        }

        return response;
    }

    private static TimeSpan GetRateLimitDelay(HttpResponseMessage response)
    {
        TimeSpan maxDelay = TimeSpan.FromSeconds(MaxRateLimitDelaySeconds);

        if (response.Headers.TryGetValues("retry-after", out IEnumerable<string>? retryAfterValues) &&
            double.TryParse(retryAfterValues.FirstOrDefault(), NumberFormatInfo.InvariantInfo, out double retryAfterSeconds) &&
            retryAfterSeconds > 0)
        {
            TimeSpan delay = TimeSpan.FromSeconds(retryAfterSeconds);
            return delay > maxDelay ? maxDelay : delay;
        }

        if (response.Headers.TryGetValues("x-ratelimit-reset", out IEnumerable<string>? resetValues) &&
            long.TryParse(resetValues.FirstOrDefault(), out long resetUnixSeconds))
        {
            TimeSpan wait = DateTimeOffset.FromUnixTimeSeconds(resetUnixSeconds) - DateTimeOffset.UtcNow;
            if (wait > TimeSpan.Zero)
            {
                return wait > maxDelay ? maxDelay : wait;
            }
        }

        return TimeSpan.Zero;
    }

    private static string? GetNextPageUrl(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Link", out IEnumerable<string>? linkValues))
        {
            return null;
        }

        foreach (string value in linkValues)
        {
            foreach (string part in value.Split(','))
            {
                int separator = part.IndexOf(';');
                if (separator < 0)
                {
                    continue;
                }

                string urlPart = part[..separator].Trim();
                string parameters = part[(separator + 1)..];

                if (urlPart.Length >= 2 && urlPart[0] == '<' && urlPart[^1] == '>' &&
                    (parameters.Contains("rel=\"next\"", StringComparison.Ordinal) ||
                     parameters.Contains("rel=next", StringComparison.Ordinal)))
                {
                    return urlPart[1..^1];
                }
            }
        }

        return null;
    }

    private static async Task<T?> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellationToken);
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };
}