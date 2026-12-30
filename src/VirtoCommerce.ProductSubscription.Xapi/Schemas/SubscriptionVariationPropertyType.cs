using GraphQL.Types;

namespace VirtoCommerce.ProductSubscription.Xapi.Schemas;

public class SubscriptionVariationPropertyType : ObjectGraphType<SubscriptionVariationProperty>
{
    public SubscriptionVariationPropertyType()
    {
        Name = "SubscriptionVariationProperty";
        Description = "A property that tells a variation from its siblings, such as Color: Red.";
        Field(x => x.Name).Description("The property's name in the catalog");
        Field(x => x.Label).Description("The property's display name in the requested culture, else its name");
        Field(x => x.Value).Description("The variation's value in the requested culture; several values are joined with \", \"");
    }
}
