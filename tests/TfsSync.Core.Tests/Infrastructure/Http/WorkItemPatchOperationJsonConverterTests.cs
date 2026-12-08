using System.Text.Json;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Http;

namespace TfsSync.Core.Tests.Infrastructure.Http;

public sealed class WorkItemPatchOperationJsonConverterTests
{
    [Fact]
    public void SerializePatch_WithRelationComment_WritesAttributesComment()
    {
        WorkItemPatchOperation operation = WorkItemPatchBuilder.BuildRelationLink(
            "System.LinkTypes.Related",
            7,
            new Uri("https://dev.azure.com/org/"),
            "Same goal");

        string json = TfsJsonSerializer.SerializePatch([operation]);

        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement attributes = document.RootElement[0]
            .GetProperty("value")
            .GetProperty("attributes");
        attributes.GetProperty("comment").GetString().ShouldBe("Same goal");
    }

    [Fact]
    public void SerializePatch_WithoutRelationComment_OmitsAttributes()
    {
        WorkItemPatchOperation operation = WorkItemPatchBuilder.BuildRelationLink(
            "System.LinkTypes.Related",
            7,
            new Uri("https://dev.azure.com/org/"));

        string json = TfsJsonSerializer.SerializePatch([operation]);

        using JsonDocument document = JsonDocument.Parse(json);
        document.RootElement[0]
            .GetProperty("value")
            .TryGetProperty("attributes", out _)
            .ShouldBeFalse();
    }
}
