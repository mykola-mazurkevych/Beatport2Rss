using System.Data;
using System.Reflection;

namespace Beatport2Rss.Importer.Extensions;

internal static class DataTableExtensions
{
    extension(DataTable dataTable)
    {
        public IEnumerable<TModel> ToModels<TModel>()
        {
            var constructorInfo = typeof(TModel).GetConstructors().Single();
            var constructorParameterInfos = constructorInfo.GetParameters();

            return [.. dataTable.AsEnumerable().Select(dataRow => dataRow.ToModel<TModel>(constructorInfo, constructorParameterInfos))];
        }
    }

    extension(DataRow dataRow)
    {
        private TModel ToModel<TModel>(ConstructorInfo constructorInfo, ParameterInfo[] constructorParameterInfos) =>
            (TModel)constructorInfo.Invoke(
            [
                .. constructorParameterInfos
                    .Select(parameter =>
                    {
                        var name = parameter.Name ?? throw new InvalidOperationException("Constructor parameter has no name.");
                        var value = dataRow[name];
                        return value is DBNull ? null : value;
                    }),
            ]);
    }
}
