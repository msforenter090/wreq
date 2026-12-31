namespace Wreq.Core.Seeding;

/// <summary>The opposite of <see cref="SeedReader"/>, which reads what is written here as the same file again.</summary>
public interface ISeedWriter
{
    string Write(SeedFile file);
}
