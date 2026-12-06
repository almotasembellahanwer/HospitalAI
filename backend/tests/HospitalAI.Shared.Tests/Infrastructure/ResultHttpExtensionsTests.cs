using HospitalAI.Shared.Infrastructure.Http;
using HospitalAI.Shared.Kernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace HospitalAI.Shared.Tests.Infrastructure;

public class ResultHttpExtensionsTests
{
    [Fact]
    public void Successful_result_maps_to_204()
    {
        var http = Result.Success().ToHttpResult();

        Assert.IsType<NoContent>(http);
    }

    [Fact]
    public void Successful_typed_result_maps_to_200_with_value()
    {
        Result<string> result = "ok";

        var http = Assert.IsType<Ok<string>>(result.ToHttpResult());

        Assert.Equal("ok", http.Value);
    }

    [Theory]
    [InlineData(ErrorType.NotFound, StatusCodes.Status404NotFound)]
    [InlineData(ErrorType.Conflict, StatusCodes.Status409Conflict)]
    [InlineData(ErrorType.Unauthorized, StatusCodes.Status401Unauthorized)]
    [InlineData(ErrorType.Forbidden, StatusCodes.Status403Forbidden)]
    [InlineData(ErrorType.Unavailable, StatusCodes.Status503ServiceUnavailable)]
    [InlineData(ErrorType.Failure, StatusCodes.Status400BadRequest)]
    public void Error_maps_to_problem_details_with_status_and_code(ErrorType type, int expectedStatus)
    {
        Result result = new Error("visit.already_signed", "Visit is already signed.", type);

        var problem = Assert.IsType<ProblemHttpResult>(result.ToHttpResult());

        Assert.Equal(expectedStatus, problem.StatusCode);
        Assert.Equal("visit.already_signed", problem.ProblemDetails.Extensions["code"]);
        Assert.Equal("Visit is already signed.", problem.ProblemDetails.Detail);
    }

    [Fact]
    public void Validation_error_maps_to_400_with_field_errors()
    {
        Result<int> result = Error.Validation(new Dictionary<string, string[]>
        {
            ["FirstName"] = ["First name is required."],
        });

        var problem = Assert.IsType<ValidationProblem>(result.ToHttpResult());

        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal(["First name is required."], problem.ProblemDetails.Errors["FirstName"]);
        Assert.Equal("validation_failed", problem.ProblemDetails.Extensions["code"]);
    }
}
