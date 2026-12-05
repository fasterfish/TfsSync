using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Domain;

public sealed class WorkItemPatchOperationTests
{
    [Fact]
    public void AddField_BuildsAddOperationForFieldPath()
    {
        WorkItemPatchOperation operation = WorkItemPatchOperation.AddField("System.Title", "Hello");

        operation.Kind.ShouldBe(PatchOperationKind.Add);
        operation.Path.ShouldBe("/fields/System.Title");
        operation.Value.ShouldBe("Hello");
    }

    [Fact]
    public void ReplaceField_BuildsReplaceOperationForFieldPath()
    {
        WorkItemPatchOperation operation = WorkItemPatchOperation.ReplaceField("Microsoft.VSTS.Common.Priority", "1");

        operation.Kind.ShouldBe(PatchOperationKind.Replace);
        operation.Path.ShouldBe("/fields/Microsoft.VSTS.Common.Priority");
        operation.Value.ShouldBe("1");
    }

    [Fact]
    public void RemoveField_BuildsRemoveOperationWithoutValue()
    {
        WorkItemPatchOperation operation = WorkItemPatchOperation.RemoveField("System.Tags");

        operation.Kind.ShouldBe(PatchOperationKind.Remove);
        operation.Path.ShouldBe("/fields/System.Tags");
        operation.Value.ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void FieldPath_WithBlankFieldName_ThrowsArgumentException(string fieldName)
    {
        Should.Throw<ArgumentException>(() => WorkItemPatchOperation.FieldPath(fieldName));
    }

    [Fact]
    public void AddField_WithNullValue_ThrowsArgumentNullException()
    {
        Should.Throw<ArgumentNullException>(() => WorkItemPatchOperation.AddField("System.Title", null!));
    }

    [Fact]
    public void AddField_WithBlankFieldName_ThrowsArgumentException()
    {
        Should.Throw<ArgumentException>(() => WorkItemPatchOperation.AddField(" ", "value"));
    }
}
