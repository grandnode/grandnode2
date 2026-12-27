using Grand.Module.Api.Commands.Models.Common;
using Grand.Module.Api.Models.Common;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Infrastructure.Configuration;
using Grand.Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

#pragma warning disable CS0618 //API users stay supported until removed

namespace Grand.Module.Api.Controllers;

[ApiController]
[Area("Api")]
[Route("[area]/[controller]/[action]")]
[ApiExplorerSettings(IgnoreApi = false, GroupName = "v1")]
public class TokenController : Controller
{
    private readonly IMediator _mediator;
    private readonly IUserApiService _userApiService;

    public TokenController(IMediator mediator, IUserApiService userApiService)
    {
        _userApiService = userApiService;
        _mediator = mediator;
    }

    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [HttpPost]
    [EnableRateLimiting(SecurityConfig.ApiLoginRateLimitPolicy)]
    public async Task<IActionResult> Create([FromBody] LoginModel model)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        var claims = new Dictionary<string, string?> {
            { "Email", model.Email }
        };
        var user = await _userApiService.GetUserByEmail(model.Email);
        if (user != null)
            claims.Add("Token", user.Token);

        var token = await _mediator.Send(new GenerateTokenCommand { Claims = claims });
        return Content(token);
    }
}