using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SubtitlesOnDemand;

[ApiController]
[Authorize(Policy = "RequiresElevation")]
[Route("SubtitlesOnDemand")]
public sealed class StatisticsController : ControllerBase
{
    private readonly SubtitleDownloader _downloader;

    public StatisticsController(SubtitleDownloader downloader)
    {
        _downloader = downloader;
    }

    [HttpGet("Statistics")]
    public IActionResult GetStatistics()
    {
        return Ok(_downloader.GetDailyStatistics());
    }
}
