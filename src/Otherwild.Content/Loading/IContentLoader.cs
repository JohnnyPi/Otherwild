#nullable enable
namespace Otherwild.Content;

public interface IContentLoader
{
    ContentLoadResult Load(IContentSource source, ContentLoadOptions options);
}
