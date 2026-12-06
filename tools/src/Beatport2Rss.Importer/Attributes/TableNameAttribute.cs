namespace Beatport2Rss.Importer.Attributes;

[AttributeUsage(AttributeTargets.Class)]
internal sealed class TableNameAttribute(string tableName) :
    Attribute
{
    public string TableName { get; } = tableName;
}