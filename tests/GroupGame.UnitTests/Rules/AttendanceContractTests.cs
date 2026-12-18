using System.Text.Json;
using System.Text.Json.Serialization;
using GroupGame.Application.Features.Attendance;
using Xunit;

namespace GroupGame.UnitTests.Rules;

public sealed class AttendanceContractTests
{
    [Fact]
    public void AttendanceMarkRequest_DeserializesPaidFalse()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        var json = "{\"marks\":[{\"userId\":\"11111111-1111-1111-1111-111111111111\",\"status\":\"Attended\",\"paid\":false}]}";
        var command = JsonSerializer.Deserialize<MarkGameAttendanceCommand>(json, options);
        Assert.NotNull(command);
        Assert.NotNull(command!.Marks);
        Assert.False(command.Marks![0].Paid);
    }

    [Fact]
    public void AttendanceMarkRequest_ConstructorContainsPaid()
    {
        var parameters = typeof(AttendanceMarkRequest).GetConstructors()[0].GetParameters();
        Assert.Contains(parameters, parameter => parameter.Name == "Paid" && parameter.ParameterType == typeof(bool));
    }
}
