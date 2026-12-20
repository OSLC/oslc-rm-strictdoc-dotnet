using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using NSubstitute;
using OSLC4Net.Domains.RequirementsManagement;
using StrictDocOslcRm.Controllers;
using StrictDocOslcRm.Services;

namespace StrictDocOslcRm.Tests;

public class RequirementControllerTests : IAsyncDisposable
{
    private readonly RequirementController _controller;
    private readonly IStrictDocService _strictDocService;
    private readonly IBaseUrlService _baseUrlService;
    private readonly ILogger<RequirementController> _logger;

    public RequirementControllerTests()
    {
        _strictDocService = Substitute.For<IStrictDocService>();
        _baseUrlService = Substitute.For<IBaseUrlService>();
        _logger = Substitute.For<ILogger<RequirementController>>();

        _controller = new RequirementController(_logger, _baseUrlService, _strictDocService);
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext(),
        };
    }

    public ValueTask DisposeAsync()
    {
        try
        {
            _controller.Dispose();
        }
        catch
        {
            // Ignore any exceptions during disposal
        }
        return ValueTask.CompletedTask;
    }

    [Test]
    public async Task GetRequirementResource_ReturnsOk()
    {
        // Arrange
        var uid = "REQ-001";
        var baseUrl = "http://localhost:8080";
        _baseUrlService.GetBaseUrl().Returns(baseUrl);

        var requirement = new Requirement
        {
            Identifier = uid,
            Title = "Test Requirement",
            Description = "This is a test requirement",
        };
        _strictDocService.GetRequirementByUidAsync(uid).Returns(requirement);

        // Act
        var result = await _controller
            .GetRequirementResource(uid, null, null)
            .ConfigureAwait(false);

        // Assert
        var okResult = result as OkObjectResult;
        var returnedRequirement = okResult?.Value as Requirement;
        await Assert
            .That(returnedRequirement?.InstanceShape)
            .IsEqualTo(new Uri($"{baseUrl}/oslc/shapes/requirement"));
        await Assert
            .That(_controller.Response.Headers.Link.ToString())
            .Contains(
                $"<{baseUrl}/oslc/shapes/requirement>; rel=\"http://open-services.net/ns/core#instanceShape\""
            );
        await Verify(okResult?.Value).ConfigureAwait(false);
    }
}
