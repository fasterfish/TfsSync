using TfsSync.Core.Application;
using TfsSync.Core.Domain;
using TfsSync.Core.Tests.TestSupport;

namespace TfsSync.Core.Tests.Application;

public sealed class AttachmentPathResolverTests
{
    [Fact]
    public void Resolve_ValidRelativeNestedPath_ReturnsAbsolutePath()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string expected = directory.WriteFile("docs/images/diagram.png", "image");

        AttachmentPathResolution result =
            AttachmentPathResolver.Resolve(directory.Path, "docs/images/diagram.png");

        result.IsSuccess.ShouldBeTrue();
        result.FullPath.ShouldBe(expected);
        result.ErrorCode.ShouldBeNull();
        result.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public void Resolve_BaseDirectoryInsideManifestRoot_ResolvesRelativeToBase()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string expected = directory.WriteFile("docs/sub/picture.png", "image");
        string baseDirectory = Path.Combine(directory.Path, "docs", "sub");

        AttachmentPathResolution result =
            AttachmentPathResolver.Resolve(directory.Path, "picture.png", baseDirectory);

        result.IsSuccess.ShouldBeTrue();
        result.FullPath.ShouldBe(expected);
    }

    [Fact]
    public void Resolve_MissingFile_ReportsAttachmentFileNotFound()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        AttachmentPathResolution result =
            AttachmentPathResolver.Resolve(directory.Path, "docs/missing.png");

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ValidationCodes.AttachmentFileNotFound);
        result.FullPath.ShouldBeNull();
    }

    [Theory]
    [InlineData("/etc/passwd")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("C:/Windows/win.ini")]
    public void Resolve_AbsolutePath_ReportsOutOfBounds(string path)
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        AttachmentPathResolution result =
            AttachmentPathResolver.Resolve(directory.Path, path);

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ValidationCodes.AttachmentPathOutOfBounds);
    }

    [Fact]
    public void Resolve_ParentTraversal_ReportsOutOfBounds()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string root = Path.Combine(directory.Path, "root");
        Directory.CreateDirectory(root);
        directory.WriteFile("secret.png", "secret");

        AttachmentPathResolution result =
            AttachmentPathResolver.Resolve(root, "../secret.png");

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ValidationCodes.AttachmentPathOutOfBounds);
    }

    [Fact]
    public void Resolve_SiblingPrefixEscape_ReportsOutOfBounds()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string root = Path.Combine(directory.Path, "root");
        Directory.CreateDirectory(root);
        directory.WriteFile("root2/file.png", "image");

        AttachmentPathResolution result =
            AttachmentPathResolver.Resolve(root, "../root2/file.png");

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ValidationCodes.AttachmentPathOutOfBounds);
    }

    [Fact]
    public void Resolve_FileUri_ReportsOutOfBounds()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        AttachmentPathResolution result =
            AttachmentPathResolver.Resolve(directory.Path, "file:///tmp/image.png");

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ValidationCodes.AttachmentPathOutOfBounds);
    }
}
