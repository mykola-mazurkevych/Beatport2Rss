using Beatport2Rss.Api.Domain.UserPlans;

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Beatport2Rss.Api.Infrastructure.Persistence.ValueConverters;

internal sealed class UserPlanIdValueConverter() :
    ValueConverter<UserPlanId, Guid>(
        userPlanId => userPlanId.Value,
        value => UserPlanId.Create(value));
