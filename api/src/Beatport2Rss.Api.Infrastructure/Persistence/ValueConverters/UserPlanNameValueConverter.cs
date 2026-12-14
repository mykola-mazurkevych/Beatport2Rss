using Beatport2Rss.Api.Domain.UserPlans;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Beatport2Rss.Api.Infrastructure.Persistence.ValueConverters;

internal sealed class UserPlanNameValueConverter() :
    ValueConverter<UserPlanName, string>(
        userPlanName => userPlanName.Value,
        value => UserPlanName.Create(value));
