using HospitalAI.Shared.Kernel;

namespace HospitalAI.Shared.Tests.Kernel;

public class ResultTests
{
    [Fact]
    public void Success_has_no_error()
    {
        var result = Result.Success();

        Assert.True(result.IsSuccess);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Error_converts_implicitly_to_a_failed_result()
    {
        var error = Error.NotFound("visit.not_found", "Visit was not found.");

        Result result = error;

        Assert.False(result.IsSuccess);
        Assert.Equal(error, result.Error);
    }

    [Fact]
    public void Value_converts_implicitly_to_a_successful_typed_result()
    {
        Result<int> result = 42;

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
    }

    [Fact]
    public void Error_converts_implicitly_to_a_failed_typed_result()
    {
        Result<int> result = Error.Conflict("visit.already_signed", "Visit is already signed.");

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Conflict, result.Error!.Type);
    }

    [Fact]
    public void Reading_value_of_a_failed_result_throws()
    {
        Result<int> result = Error.NotFound("x", "y");

        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void Validation_error_carries_field_messages()
    {
        var error = Error.Validation(new Dictionary<string, string[]>
        {
            ["FirstName"] = ["First name is required."],
        });

        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(["First name is required."], error.ValidationErrors!["FirstName"]);
    }
}
