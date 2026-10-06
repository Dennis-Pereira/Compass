using System.Text.Json;
using Compass.Api.Contracts;

namespace Compass.Tests.Api;

public class ApiResponseTests
{
    [Fact]
    public void Ok_IsSuccessful_WithData()
    {
        var response = ApiResponse<string>.Ok("value");

        Assert.True(response.Success);
        Assert.Equal("Operation completed successfully.", response.Message);
        Assert.Null(response.Exception);
        Assert.Equal("value", response.Data);
    }

    [Fact]
    public void Fail_IsNotSuccessful()
    {
        var response = ApiResponse<object>.Fail();

        Assert.False(response.Success);
        Assert.Equal("Operation failed.", response.Message);
        Assert.Null(response.Exception);
        Assert.Null(response.Data);
    }

    [Fact]
    public void Serializes_WithCamelCaseEnvelope()
    {
        // ASP.NET Core serializes responses with the Web defaults.
        var json = JsonSerializer.Serialize(ApiResponse<object>.Fail(), new JsonSerializerOptions(JsonSerializerDefaults.Web));

        var names = JsonDocument.Parse(json).RootElement.EnumerateObject().Select(p => p.Name);

        Assert.Equal(["success", "message", "exception", "data"], names);
    }
}
