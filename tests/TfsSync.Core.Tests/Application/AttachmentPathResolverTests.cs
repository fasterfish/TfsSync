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

    [Fact]
    public void Resolve_FileSymlinkOutsideSandbox_IsRejectedBySeamAndRealFileSystem()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string root = Path.Combine(directory.Path, "root");
        Directory.CreateDirectory(root);
        string link = directory.WriteFile("root/link.png", "image");
        string secret = directory.WriteFile("secret.png", "secret");

        AttachmentPathResolution seam = AttachmentPathResolver.Resolve(
            root,
            "link.png",
            null,
            path => string.Equals(path, link, StringComparison.Ordinal) ? secret : null);

        seam.IsSuccess.ShouldBeFalse();
        seam.ErrorCode.ShouldBe(ValidationCodes.AttachmentPathOutOfBounds);

        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.Delete(link);
        File.CreateSymbolicLink(link, secret);
        AttachmentPathResolver.Resolve(root, "link.png").ErrorCode
            .ShouldBe(ValidationCodes.AttachmentPathOutOfBounds);
    }

    [Fact]
    public void Resolve_AncestorDirectorySymlinkOutsideSandbox_ReportsOutOfBounds()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string root = Path.Combine(directory.Path, "root");
        directory.WriteFile("root/images/diagram.png", "image");
        string images = Path.GetFullPath(Path.Combine(root, "images"));
        string outside = Path.Combine(directory.Path, "outside");
        Directory.CreateDirectory(outside);

        AttachmentPathResolution result = AttachmentPathResolver.Resolve(
            root,
            "images/diagram.png",
            null,
            path => string.Equals(path, images, StringComparison.Ordinal) ? outside : null);

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ValidationCodes.AttachmentPathOutOfBounds);
        result.ErrorMessage.ShouldNotBeNull().ShouldContain("symbolic link");
    }

    [Fact]
    public void Resolve_SymlinkInsideSandbox_Succeeds()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string root = Path.Combine(directory.Path, "root");
        Directory.CreateDirectory(root);
        string link = directory.WriteFile("root/link.png", "image");
        string real = directory.WriteFile("root/real.png", "image");

        AttachmentPathResolution result = AttachmentPathResolver.Resolve(
            root,
            "link.png",
            null,
            path => string.Equals(path, link, StringComparison.Ordinal) ? real : null);

        result.IsSuccess.ShouldBeTrue();
        result.FullPath.ShouldBe(link);
    }
}
