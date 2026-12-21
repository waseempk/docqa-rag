using Microsoft.AspNetCore.Mvc;

namespace DocQa.Api.Controllers;

[ApiController]
public class HealthController : ControllerBase
{
    [HttpGet("/health")]
    public string Health() => "ok";
}
