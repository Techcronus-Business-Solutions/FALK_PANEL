using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Falk.CustomAPI
{
    public class OrderProductPricingCalculation : CustomAPIBase
    {
        public OrderProductPricingCalculation() : base(typeof(OrderProductPricingCalculation)) { }

        #region Private Variables
        private IOrganizationService service { get; set; }
        private IPluginExecutionContext context { get; set; }
        private ITracingService tracingService { get; set; }
        private Entity targetEntity { get; set; }
        #endregion

        protected override void ExecuteCrmPlugin(LocalPluginContext localcontext)
        {
            if (localcontext == null)
                throw new ArgumentNullException(nameof(localcontext));

            InitProperties(localcontext);

            try
            {
                var product = GetInputRef("Product");
                var panelThickness = GetInputRef("PanelThickness");
                var tier = GetInputRef("PriceLevelTier");
                var exteriorFinish = GetInputRef("ExteriorFinish");
                var interiorFinish = GetInputRef("InteriorFinish");
                var exteriorGauge = GetInputRef("ExteriorGauge");
                var interiorGauge = GetInputRef("InteriorGauge");
                int? exteriorColorCategory = GetInputChoice("OrderExteriorColorCategory", false);
                var exteriorColor = GetInputRef("ExteriorColor", false);
                int? interiorColorCategory = GetInputChoice("OrderInteriorColorCategory", false);
                var interiorColor = GetInputRef("InteriorColor", false);
                int? interiorEmboss = GetInputChoice("InteriorEmboss");
                int? exteriorEmboss = GetInputChoice("ExteriorEmboss");

                var orderProduct = GetInputRef("Target");

                // get tracsaction currency from order product
                Entity orderProductEntity = service.Retrieve("salesorderdetail", orderProduct.Id, new ColumnSet("transactioncurrencyid", "salesorderid"));
                var transactionCurrency = GetCurrencyExchangeRate(service, orderProductEntity.GetAttributeValue<EntityReference>("transactioncurrencyid"));

                string interiorCategoryText = GetColorCategoryText(interiorColorCategory);
                string exteriorCategoryText = GetColorCategoryText(exteriorColorCategory);

                //throw new InvalidPluginExecutionException(exteriorFinish.Name + " " + exteriorColor.Name + " " + exteriorGauge.Name + " Color Category: " + interiorColor.Name + " tier: " + tier.Name + " exterior EMboss: " + exteriorEmboss + " Interior Emboss: " + interiorEmboss);

                #region Calculate Interior/Exterior Finish Price
                var interiorConditions = new Dictionary<string, object>
                {
                    { "tbs_paneltype", product.Id },
                    { "tbs_panelthickness", panelThickness.Id },
                    { "tbs_interiorfinish", interiorFinish.Id },
                    { "tbs_interiorgauge", interiorGauge.Id }
                };

                decimal interiorPrice = 0;
                bool interiorFound = false;

                if (interiorColor != null)
                {
                    interiorConditions.Add("tbs_interiorcolorcategory", interiorColor.Id);

                    interiorPrice = GetPrice(
                        "tbs_pricingmasterinterior",
                        "tbs_interiorprice",
                        interiorConditions,
                        out interiorFound);
                }

                if (!interiorFound && interiorColorCategory != null)
                {
                    interiorPrice = GetPriceByCategory(
                        "tbs_pricingmasterinterior",
                        "tbs_interiorprice",
                        interiorConditions,
                        "tbs_interiorcolorcategory",
                        interiorColorCategory.Value,
                        out interiorFound);
                }

                var exteriorConditions = new Dictionary<string, object>
                {
                    { "tbs_paneltype", product.Id },
                    { "tbs_panelthickness", panelThickness.Id },
                    { "tbs_exteriorfinish", exteriorFinish.Id },
                    { "tbs_exteriorgauge", exteriorGauge.Id }
                };

                decimal exteriorPrice = 0;
                bool exteriorFound = false;

                if (exteriorColor != null)
                {
                    exteriorConditions.Add("tbs_exteriorcolorcategory", exteriorColor.Id);

                    exteriorPrice = GetPrice(
                        "tbs_pricingmasterexterior",
                        "tbs_exteriorprice",
                        exteriorConditions,
                        out exteriorFound);
                }

                if (!exteriorFound && !string.IsNullOrEmpty(exteriorCategoryText))
                {
                    exteriorPrice = GetPriceByCategory(
                        "tbs_pricingmasterexterior",
                        "tbs_exteriorprice",
                        exteriorConditions,
                        "tbs_exteriorcolorcategory",
                        exteriorColorCategory.Value,
                        out exteriorFound);
                }

                interiorPrice *= transactionCurrency.exchangeRate;
                exteriorPrice *= transactionCurrency.exchangeRate;

                context.OutputParameters["InteriorPrice"] = new Money(interiorPrice);
                context.OutputParameters["ExteriorPrice"] = new Money(exteriorPrice);
                #endregion

                #region Calculate Interior/Exterior Emboss Price
                decimal interiorEmbossPrice = 0;
                decimal exteriorEmbossPrice = 0;

                if (interiorEmboss == 1) // No
                {
                    interiorEmbossPrice = GetEmbossPrice(panelThickness.Id);
                }

                if (exteriorEmboss == 1) // No
                {
                    exteriorEmbossPrice = GetEmbossPrice(panelThickness.Id);
                }

                interiorEmbossPrice *= transactionCurrency.exchangeRate;
                exteriorEmbossPrice *= transactionCurrency.exchangeRate;

                context.OutputParameters["InteriorEmbossPrice"] = new Money(interiorEmbossPrice);
                context.OutputParameters["ExteriorEmbossPrice"] = new Money(exteriorEmbossPrice);
                #endregion

                #region Calculate Base Price
                if (panelThickness == null || tier == null)
                {
                    //target["tbs_baseprice"] = null;
                    return;
                }

                Entity tierRecord = service.Retrieve("tbs_tier", tier.Id, new ColumnSet("tbs_multiplier"));

                decimal multiplier = Convert.ToDecimal(tierRecord.GetAttributeValue<int>("tbs_multiplier"));

                Entity thickness = service.Retrieve("tbs_thickness", panelThickness.Id, new ColumnSet("tbs_baseprice"));

                Money basePriceMoney = thickness.GetAttributeValue<Money>("tbs_baseprice");

                if (basePriceMoney == null)
                {
                    //target["tbs_baseprice"] = null;
                    return;
                }

                decimal calculatedPrice = (basePriceMoney.Value * multiplier * transactionCurrency.exchangeRate) / 100m;
                #endregion

                #region Save Record In Order Product
                Entity salesorderdetail = new Entity("salesorderdetail", orderProduct.Id);

                salesorderdetail.Attributes.Clear();
                salesorderdetail.Id = orderProduct.Id;

                salesorderdetail["tbs_interiorprice"] = new Money(roundValues(interiorPrice));
                salesorderdetail["tbs_exteriorprice"] = new Money(roundValues(exteriorPrice));
                salesorderdetail["tbs_ribbingmodelsweatherprice"] = new Money(0);
                salesorderdetail["tbs_ribbingmodeusinteriorprice"] = new Money(0);
                salesorderdetail["tbs_embossinglsweatherprice"] = new Money(roundValues(exteriorEmbossPrice));
                salesorderdetail["tbs_embossingusinteriorprice"] = new Money(roundValues(interiorEmbossPrice));
                salesorderdetail["tbs_baseprice"] = new Money(roundValues(calculatedPrice));

                decimal totalPropertyPrice = roundValues(interiorPrice) + roundValues(exteriorPrice) + roundValues(interiorEmbossPrice) + roundValues(exteriorEmbossPrice);
                salesorderdetail["tbs_totalpropertiesprice"] = new Money(roundValues(totalPropertyPrice));

                decimal usPrice = roundValues(calculatedPrice) + roundValues(totalPropertyPrice);
                tracingService.Trace(usPrice.ToString());
                // --- Territory & Product Markup Calculation ---
                try
                {
                    EntityReference orderRef = orderProductEntity.GetAttributeValue<EntityReference>("salesorderid");
                    if (orderRef != null && product != null)
                    {
                        string region = GetTerritoryRegion(orderRef.Id);
                        tracingService.Trace($"Resolved Region: {region}");

                        if (!string.IsNullOrEmpty(region))
                        {
                            Entity productEntity = service.Retrieve(product.LogicalName, product.Id, new ColumnSet("name"));
                            string productName = productEntity.GetAttributeValue<string>("name") ?? string.Empty;
                            tracingService.Trace($"Product Name: {productName}");

                            decimal markupMultiplier = 1.0m;

                            if (region.Equals("Canada East", StringComparison.OrdinalIgnoreCase))
                            {
                                if (productName.IndexOf("SSR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    productName.IndexOf("RRP", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    markupMultiplier = 1.05m;
                                }
                                else if (productName.IndexOf("CSW", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    markupMultiplier = 1.03m;
                                }
                            }
                            else if (region.Equals("Canada West", StringComparison.OrdinalIgnoreCase))
                            {
                                if (productName.IndexOf("SSR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    productName.IndexOf("RRP", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    markupMultiplier = 1.05m;
                                }
                                else if (productName.IndexOf("CSW", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    productName.IndexOf("HFW", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    markupMultiplier = 1.03m;
                                }
                            }

                            usPrice *= markupMultiplier;
                            tracingService.Trace($"US Price after Markup ({markupMultiplier}): {usPrice}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    tracingService.Trace($"Error applying markup: {ex.Message}");
                }

                decimal finalUsPrice = roundValues(usPrice);
                salesorderdetail["tbs_usprice"] = new Money(finalUsPrice);
                tracingService.Trace($"Final US Price: {finalUsPrice}");

                Entity order = service.Retrieve("salesorderdetail", orderProduct.Id, new ColumnSet("quantity", "tbs_usdpriceadjustment","tbs_accessoriespricetotal", "tbs_trimspricetotal", "tbs_sqftamount"));
                decimal sqft = order.GetAttributeValue<decimal>("quantity");
                tracingService.Trace(sqft.ToString());

                decimal upcharge = 0;
                decimal fx = transactionCurrency.exchangeRate;

                if (sqft > 0)
                {
                    if (sqft < 1000)
                    {
                        upcharge = (finalUsPrice * 0.10m) + ((1200m * fx) / sqft);
                        tracingService.Trace($"Upcharge (<1000): ({finalUsPrice} * 0.10) + ((1200 * {fx}) / {sqft}) = {upcharge}");
                    }
                    else if (sqft < 3500)
                    {
                        upcharge = (finalUsPrice * 0.10m) + ((750m * fx) / sqft);
                        tracingService.Trace($"Upcharge (<3500): ({finalUsPrice} * 0.10) + ((750 * {fx}) / {sqft}) = {upcharge}");
                    }
                }
                decimal finalUpcharge = roundValues(upcharge);
                tracingService.Trace($"Upcharge: {finalUpcharge}");

                salesorderdetail["tbs_smallorderupcharge"] = new Money(finalUpcharge);


                decimal usdAdjustment = order.GetAttributeValue<Money>("tbs_usdpriceadjustment")?.Value ?? 0;
                decimal accessoriesTotal = order.GetAttributeValue<Money>("tbs_accessoriespricetotal")?.Value ?? 0;
                decimal trimsTotal = order.GetAttributeValue<Money>("tbs_trimspricetotal")?.Value ?? 0;

                // Panel + Upcharge + Adjustment per sqft
                decimal panelAndUpchargePerSqft = finalUsPrice + roundValues(usdAdjustment) + finalUpcharge;

                decimal exactTotal = roundValues(sqft * panelAndUpchargePerSqft)
                                   + roundValues(accessoriesTotal)
                                   + roundValues(trimsTotal);

                // True unit price per sqft including accessories and trims
                decimal systemPricePerUnit = sqft > 0
                    ? Math.Round(exactTotal / sqft, 4, MidpointRounding.AwayFromZero)
                    : panelAndUpchargePerSqft;

                tracingService.Trace($"panelAndUpcharge={panelAndUpchargePerSqft}, exactTotal={exactTotal}, systemPricePerUnit={systemPricePerUnit}");

                // If tbs_sqftamount should include accessories/trims per sqft:
                salesorderdetail["tbs_sqftamount"] = new Money(panelAndUpchargePerSqft);
                salesorderdetail["ispriceoverridden"] = true;
                salesorderdetail["priceperunit"] = new Money(systemPricePerUnit);
                service.Update(salesorderdetail);
                #endregion
            }
            catch (Exception ex)
            {
                tracingService.Trace("OrderProductPricingCalculation Custom API Exception: {0}", ex.ToString());
                throw new InvalidPluginExecutionException($"Error in OrderProductPricingCalculation Custom API: {ex.Message}");
            }
        }

        private decimal roundValues(decimal value)
        {
            return Math.Round(value, 2, MidpointRounding.AwayFromZero);
        }

        private EntityReference GetInputRef(string parameterName, bool required = true)
        {
            if (!context.InputParameters.Contains(parameterName))
            {
                if (required)
                    throw new InvalidPluginExecutionException($"Input parameter '{parameterName}' is missing.");

                return null;
            }

            if (context.InputParameters[parameterName] == null)
            {
                if (required)
                    throw new InvalidPluginExecutionException($"Input parameter '{parameterName}' is null.");

                return null;
            }

            if (!(context.InputParameters[parameterName] is EntityReference entityReference))
                throw new InvalidPluginExecutionException($"Input parameter '{parameterName}' is invalid.");

            return entityReference;
        }

        private string GetTerritoryRegion(Guid opportunityId)
        {
            try
            {
                //Fetch Order Territory
                Entity order = service.Retrieve("salesorder", opportunityId, new ColumnSet("tbs_territory", "transactioncurrencyid"));


                EntityReference territoryRef = order.GetAttributeValue<EntityReference>("tbs_territory")
                                            ?? order.GetAttributeValue<EntityReference>("tbs_territory");

                EntityReference currencyRef = order.GetAttributeValue<EntityReference>("transactioncurrencyid")
                                           ?? order.GetAttributeValue<EntityReference>("transactioncurrencyid");

                if (territoryRef == null || currencyRef == null)
                    return string.Empty;

                // Validate Currency Code is CAD
                Entity fetchCurrency = service.Retrieve(currencyRef.LogicalName, currencyRef.Id, new ColumnSet("isocurrencycode"));
                string currencyCode = fetchCurrency.GetAttributeValue<string>("isocurrencycode");

                if (string.IsNullOrEmpty(currencyCode) || !currencyCode.Equals("CAD", StringComparison.OrdinalIgnoreCase))
                {
                    return string.Empty; // If not CAD, return
                }

                //Fetch Territory record and its parent
                Entity territory = service.Retrieve(territoryRef.LogicalName, territoryRef.Id, new ColumnSet("name", "parentterritoryid"));
                string territoryName = territory.GetAttributeValue<string>("name");

                if (!string.IsNullOrEmpty(territoryName) && (territoryName.Equals("Canada East", StringComparison.OrdinalIgnoreCase) || territoryName.Equals("Canada West", StringComparison.OrdinalIgnoreCase)))
                {
                    return territoryName;
                }

                // If not Canada East/West directly, check Parent Territory
                EntityReference parentRef = territory.GetAttributeValue<EntityReference>("parentterritoryid");
                if (parentRef != null)
                {
                    Entity parentTerritory = service.Retrieve(parentRef.LogicalName, parentRef.Id, new ColumnSet("name"));
                    string parentName = parentTerritory.GetAttributeValue<string>("name");

                    if (!string.IsNullOrEmpty(parentName) && (parentName.Equals("Canada East", StringComparison.OrdinalIgnoreCase) || parentName.Equals("Canada West", StringComparison.OrdinalIgnoreCase)))
                    {
                        return parentName;
                    }
                }
            }
            catch (Exception ex)
            {
                tracingService.Trace($"Error resolving territory region: {ex.Message}");
            }

            return string.Empty;
        }

        private int? GetInputChoice(string parameterName, bool required = true)
        {
            if (!context.InputParameters.Contains(parameterName))
            {
                if (required)
                    throw new InvalidPluginExecutionException($"Input parameter '{parameterName}' is missing.");

                return null;
            }

            if (context.InputParameters[parameterName] == null)
                return null;

            if (!(context.InputParameters[parameterName] is int value))
                throw new InvalidPluginExecutionException($"Input parameter '{parameterName}' is invalid.");

            return value;
        }

        private decimal GetPrice(string entityName, string priceField, Dictionary<string, object> conditions, out bool found)
        {
            QueryExpression query = new QueryExpression(entityName)
            {
                ColumnSet = new ColumnSet(priceField),
                TopCount = 1
            };

            foreach (var item in conditions)
            {
                query.Criteria.AddCondition(item.Key, ConditionOperator.Equal, item.Value);
            }

            Entity record = service.RetrieveMultiple(query).Entities.FirstOrDefault();

            if (record == null)
            {
                found = false;
                return 0;
            }

            found = true;
            return record.GetAttributeValue<Money>(priceField)?.Value ?? 0;
        }

        private decimal GetEmbossPrice(Guid panelThicknessId)
        {
            Entity thickness = service.Retrieve(
                "tbs_thickness",
                panelThicknessId,
                new ColumnSet("tbs_embossingnoprice"));

            return thickness.GetAttributeValue<Money>("tbs_embossingnoprice")?.Value ?? 0;
        }

        private void InitProperties(LocalPluginContext localcontext)
        {
            //// Obtain the execution context service from the LocalContext.
            context = localcontext.PluginExecutionContext;
            if (context == null)
            {
                throw new InvalidPluginExecutionException("Failed to retrieve Plugin Execution Context !");
            }

            //Get the Organization Service from the LocalContext
            service = localcontext.OrganizationService;
            if (service == null)
            {
                throw new InvalidPluginExecutionException("Failed to retrieve Organization Service !");
            }

            //Get the Tracing Service from the LocalContext
            tracingService = localcontext.TracingService;
            if (tracingService == null)
            {
                throw new InvalidPluginExecutionException("Failed to retrieve Tracing Service !");
            }
        }
        private string GetColorCategoryText(int? category)
        {
            if (!category.HasValue)
                return null;

            switch (category.Value)
            {
                case 0:
                    return "CAT 1";

                case 1:
                    return "CAT 2";

                case 2:
                    return "CAT 3";

                case 3:
                    return "CAT 4";

                case 4:
                    return "CAT 5";

                case 5:
                    return "CAT 6";

                case 6:
                    return "Stainless Steel";

                default:
                    return null;
            }
        }
        private decimal GetPriceByCategory(string entityName, string priceField, Dictionary<string, object> conditions, string colorLookupField, int categoryValue, out bool found)
        {
            QueryExpression query = new QueryExpression(entityName)
            {
                ColumnSet = new ColumnSet(priceField, colorLookupField)
            };

            foreach (var item in conditions)
            {
                query.Criteria.AddCondition(item.Key, ConditionOperator.Equal, item.Value);
            }

            EntityCollection records = service.RetrieveMultiple(query);

            foreach (Entity record in records.Entities)
            {
                EntityReference colorRef = record.GetAttributeValue<EntityReference>(colorLookupField);

                if (colorRef == null)
                    continue;

                Entity color = service.Retrieve(colorRef.LogicalName, colorRef.Id, new ColumnSet("tbs_colorcategory"));

                int colorCategory = color.GetAttributeValue<OptionSetValue>("tbs_colorcategory")?.Value ?? -1;

                if (colorCategory == categoryValue)
                {
                    found = true;
                    return record.GetAttributeValue<Money>(priceField)?.Value ?? 0;
                }
            }
            found = false;
            return 0;
        }
    }
}
