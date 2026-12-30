using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Activities.Expressions;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.UI.WebControls;

namespace Falk_Plugins.Pricing_Master
{
    public class OpportunityProductPlugin : PluginBase
    {
        public OpportunityProductPlugin() : base(typeof(OpportunityProductPlugin)) { }
        #region Private Variables
        private IOrganizationService service { get; set; }
        private IPluginExecutionContext context { get; set; }
        private ITracingService tracingService { get; set; }
        private IOrganizationServiceFactory factory { get; set; }
        #endregion
        protected override void ExecuteCrmPlugin(LocalPluginContext localcontext)
        {

            if (localcontext == null)
            {
                throw new ArgumentNullException(nameof(localcontext));
            }
            InitProperties(localcontext);

            try
            {
                if (context.InputParameters.Contains(CONST_TARGETENTITY) && context.InputParameters[CONST_TARGETENTITY] is Entity)
                {
                    Entity targetEntity = (Entity)context.InputParameters[CONST_TARGETENTITY];
                    if (targetEntity.LogicalName == "opportunityproduct")
                    {

                        // ---------------- CREATE ----------------
                        if (context.MessageName == CONST_CREATE)
                        {
                            if (targetEntity.Contains("skippricecalculation") && targetEntity.GetAttributeValue<OptionSetValue>("skippricecalculation").Value != 1)
                            {
                                if (context.Stage == PreOperation)
                                {
                                    targetEntity["quantity"] = (decimal)0;
                                }
                                if (context.Stage == PostOperation)
                                {
                                    tracingService.Trace("create");
                                    tracingService.Trace(
                                        "skippricecalculation=" +
                                        (targetEntity.Contains("skippricecalculation")
                                            ? targetEntity.GetAttributeValue<OptionSetValue>("skippricecalculation").Value.ToString()
                                            : "NULL"));

                                    EntityReference panelThickness = targetEntity.GetAttributeValue<EntityReference>("tbs_panelthickness");
                                    EntityReference panelType = targetEntity.GetAttributeValue<EntityReference>("productid");
                                    EntityReference currencyref = targetEntity.GetAttributeValue<EntityReference>("transactioncurrencyid");

                                    tracingService.Trace("PanelThickness=" + (panelThickness == null ? "NULL" : panelThickness.Id.ToString()));
                                    tracingService.Trace("PanelType=" + (panelType == null ? "NULL" : panelType.Id.ToString()));
                                    tracingService.Trace("CurrencyRef=" + (currencyref == null ? "NULL" : currencyref.Id.ToString()));

                                    //Currency currency = GetCurrencyExchangeRate(service, currencyref);
                                    Currency currency = currencyref != null ? GetCurrencyExchangeRate(service, currencyref) : null;

                                    CreatePanelAccessories(service, targetEntity.Id, panelType, panelThickness, currency);
                                    tracingService.Trace("Panel Accessories created");

                                    CreatePanelTrims(service, targetEntity.Id, panelType, panelThickness, currency);
                                    tracingService.Trace("Panel Trims created");

                                    UpdatePanelTrimQty(service, targetEntity.Id);
                                    UpdatePanelAccessQty(service, targetEntity.Id);
                                }
                            }
                        }

                        // ---------------- UPDATE (PostOperation) ----------------
                        if (context.MessageName == CONST_UPDATE && context.Stage == PostOperation)
                        {
                            try
                            {
                                Guid oppProductId = targetEntity.Id;
                                tracingService.Trace("Opportunity ProductId = " + oppProductId.ToString());
                                UpdatePanelTrimQty(service, oppProductId);
                                UpdatePanelAccessQty(service, oppProductId);
                            }
                            catch (Exception ex)
                            {
                                throw new InvalidPluginExecutionException(ex.Message);
                            }
                        }

                        // ---------------- UPDATE (PreOperation) ----------------
                        if (context.MessageName == CONST_UPDATE && context.Stage == PreOperation)
                        {
                            try
                            {
                                Entity PreImage = context.PreEntityImages["PreImage"];

                                // Effective values: target if present, otherwise pre-image
                                EntityReference panelThickness = targetEntity.Contains("tbs_panelthickness")
                                    ? targetEntity.GetAttributeValue<EntityReference>("tbs_panelthickness")
                                    : PreImage.GetAttributeValue<EntityReference>("tbs_panelthickness");
                                EntityReference panelType = targetEntity.Contains("productid")
                                    ? targetEntity.GetAttributeValue<EntityReference>("productid")
                                    : PreImage.GetAttributeValue<EntityReference>("productid");

                                bool thicknessChanged = RefChanged(targetEntity, PreImage, "tbs_panelthickness");
                                bool colorChanged = RefChanged(targetEntity, PreImage, "tbs_interiorcolor")
                                                 || RefChanged(targetEntity, PreImage, "tbs_exteriorcolor");

                                tracingService.Trace($"thicknessChanged={thicknessChanged}, colorChanged={colorChanged}");

                                if (!thicknessChanged && !colorChanged)
                                {
                                    tracingService.Trace("Thickness and colors not changed. Skipping delete logic.");
                                    return;
                                }

                                Guid oppProductId = targetEntity.Id;
                                tracingService.Trace("Opportunity ProductId = " + oppProductId.ToString());

                                EntityReference currencyref = targetEntity.Contains("transactioncurrencyid")
                                    ? targetEntity.GetAttributeValue<EntityReference>("transactioncurrencyid")
                                    : (PreImage.Contains("transactioncurrencyid") ? PreImage.GetAttributeValue<EntityReference>("transactioncurrencyid") : null);
                                tracingService.Trace("Currency ref = " + (currencyref != null ? currencyref.Id.ToString() : "null"));
                                Currency currency = currencyref != null ? GetCurrencyExchangeRate(service, currencyref) : null;

                                DeleteOppAssociatedRecords(oppProductId);
                                tracingService.Trace("delete");

                                // New values = pre-image overlaid with target, so the NEW colors are used
                                Entity effective = new Entity("opportunityproduct");
                                foreach (var a in PreImage.Attributes) effective[a.Key] = a.Value;
                                foreach (var a in targetEntity.Attributes) effective[a.Key] = a.Value;

                                if (panelType != null && panelThickness != null)
                                {
                                    CreatePanelAccessories(service, targetEntity.Id, panelType, panelThickness, currency, effective);
                                    tracingService.Trace("Panel Accessories created");

                                    CreatePanelTrims(service, targetEntity.Id, panelType, panelThickness, currency);
                                    tracingService.Trace("Panel Trims created");

                                    UpdatePanelTrimQty(service, targetEntity.Id);
                                    UpdatePanelAccessQty(service, targetEntity.Id);
                                }
                            }
                            catch (Exception ex)
                            {
                                throw new InvalidPluginExecutionException(ex.Message);
                            }
                        }
                    }
                    else if (targetEntity.LogicalName == "tbs_opppanelaccessory")
                    {
                        if (context.Depth > 1)
                        {
                            tracingService.Trace("Exiting because plugin depth is greater than 1.");
                            return;
                        }
                        if (context.MessageName == CONST_UPDATE && context.Stage == PostOperation)
                        {
                            try
                            {
                                targetEntity = service.Retrieve("tbs_opppanelaccessory", targetEntity.Id, new ColumnSet("tbs_opportunityproduct"));
                                Guid oppProductId = targetEntity.Contains("tbs_opportunityproduct") ? targetEntity.GetAttributeValue<EntityReference>("tbs_opportunityproduct").Id : Guid.Empty;
                                UpdatePanelAccessQty(service, oppProductId);
                            }
                            catch (Exception ex)
                            {
                                throw new InvalidPluginExecutionException(ex.Message);
                            }
                        }
                    }
                    else if (targetEntity.LogicalName == "tbs_opppaneltrim")
                    {
                        if (context.Depth > 1)
                        {
                            tracingService.Trace("Exiting because plugin depth is greater than 1.");
                            return;
                        }
                        if (context.MessageName == CONST_UPDATE && context.Stage == PostOperation)
                        {
                            try
                            {
                                targetEntity = service.Retrieve("tbs_opppaneltrim", targetEntity.Id, new ColumnSet("tbs_opportunityproduct"));

                                Guid oppProductId = targetEntity.Contains("tbs_opportunityproduct") ? targetEntity.GetAttributeValue<EntityReference>("tbs_opportunityproduct").Id : Guid.Empty;
                                tracingService.Trace("Opportunity ProductId = " + oppProductId.ToString());

                                UpdatePanelTrimQty(service, oppProductId);
                                UpdatePanelAccessQty(service, oppProductId);
                            }
                            catch (Exception ex)
                            {
                                throw new InvalidPluginExecutionException(ex.Message);
                            }
                        }
                    }
                }
                else if (context.InputParameters.Contains(CONST_TARGETENTITY) && context.InputParameters[CONST_TARGETENTITY] is EntityReference)
                {
                    EntityReference targetEntity = (EntityReference)context.InputParameters[CONST_TARGETENTITY];
                    if (targetEntity.LogicalName == "opportunityproduct")
                    {
                        if (context.MessageName == CONST_DELETE && context.Stage == PreOperation)
                        {
                            Guid oppProductId = targetEntity.Id;
                            tracingService.Trace("Opportunity ProductId = " + oppProductId.ToString());
                            DeleteOppAssociatedRecords(oppProductId);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                tracingService.Trace($"CreatePanelAccessoryAndTrim Error : {ex}");
                throw new InvalidPluginExecutionException("Error occurred while creating Panel Accessory and Panel Trim records.", ex);
            }
        }

        // True only when the attribute is in the target AND differs from the pre-image
        private static bool RefChanged(Entity target, Entity pre, string attribute)
        {
            if (!target.Contains(attribute)) return false;
            return target.GetAttributeValue<EntityReference>(attribute)?.Id
                != pre.GetAttributeValue<EntityReference>(attribute)?.Id;
        }
        private void DeleteOppAssociatedRecords(Guid oppProductId)
        {
            //Delete all line items related to opp prod
            QueryExpression queryLineItem = new QueryExpression("tbs_lineitem");
            queryLineItem.ColumnSet.AllColumns = false;
            queryLineItem.Criteria.AddCondition("tbs_opportunityproduct", ConditionOperator.Equal, oppProductId);
            EntityCollection lineItems = service.RetrieveMultiple(queryLineItem);

            foreach (Entity lineItem in lineItems.Entities)
            {
                service.Delete("tbs_lineitem", lineItem.Id);
            }

            //Delete all accessories related to opp prod
            QueryExpression queryAccess = new QueryExpression("tbs_opppanelaccessory");
            queryAccess.ColumnSet.AllColumns = false;
            queryAccess.Criteria.AddCondition("tbs_opportunityproduct", ConditionOperator.Equal, oppProductId);
            EntityCollection accessories = service.RetrieveMultiple(queryAccess);

            foreach (Entity access in accessories.Entities)
            {
                service.Delete("tbs_opppanelaccessory", access.Id);
            }

            //Delete all trims related to opp prod
            QueryExpression queryTrim = new QueryExpression("tbs_opppaneltrim");
            queryTrim.ColumnSet.AllColumns = false;
            queryTrim.Criteria.AddCondition("tbs_opportunityproduct", ConditionOperator.Equal, oppProductId);
            EntityCollection trims = service.RetrieveMultiple(queryTrim);

            foreach (Entity trim in trims.Entities)
            {
                service.Delete("tbs_opppaneltrim", trim.Id);
            }
        }
        private void CreatePanelAccessories(IOrganizationService service, Guid opportunityProductId, EntityReference panelType, EntityReference panelThickness, Currency currencyIsoCode, Entity effectiveValues = null)
        {
            try
            {
                Entity oppForCurrency = service.Retrieve("opportunityproduct", opportunityProductId,
                    new ColumnSet("transactioncurrencyid", "opportunityid"));

                EntityReference curRef = oppForCurrency.GetAttributeValue<EntityReference>("transactioncurrencyid");

                if (curRef == null)
                {
                    EntityReference oppRef = oppForCurrency.GetAttributeValue<EntityReference>("opportunityid");
                    if (oppRef != null)
                    {
                        Entity opp = service.Retrieve("opportunity", oppRef.Id, new ColumnSet("transactioncurrencyid"));
                        curRef = opp.GetAttributeValue<EntityReference>("transactioncurrencyid");
                    }
                }

                if (curRef != null)
                    currencyIsoCode = GetCurrencyExchangeRate(service, curRef);

                tracingService.Trace($"Currency: {currencyIsoCode?.isoCode}, Rate: {currencyIsoCode?.exchangeRate}");
                #region List Accessories
                QueryExpression query = new QueryExpression("tbs_accessory");
                query.ColumnSet.AddColumns("tbs_accessoryid", "tbs_salesid");
                LinkEntity pricing = query.AddLink("tbs_accessorypricing", "tbs_accessorypricing", "tbs_accessorypricingid");
                pricing.EntityAlias = "pricing";
                pricing.Columns.AddColumns("tbs_price", "tbs_unit", "tbs_canadacustomermargin", "tbs_finish", "tbs_canadacustomerprice");
                LinkEntity thickness = query.AddLink("tbs_accessory_tbs_thickness", "tbs_accessoryid", "tbs_accessoryid");
                thickness.EntityAlias = "thickness";
                thickness.LinkCriteria.AddCondition("tbs_thicknessid", ConditionOperator.Equal, panelThickness.Id);
                LinkEntity cat = query.AddLink("tbs_itemcategory", "tbs_itemcategory", "tbs_itemcategoryid", JoinOperator.LeftOuter);
                cat.EntityAlias = "cat";

                LinkEntity rule = cat.AddLink("tbs_accessoryrules", "tbs_itemcategoryid", "tbs_category", JoinOperator.LeftOuter);
                rule.EntityAlias = "rule";
                rule.Columns.AddColumn("tbs_ruleclass");
                rule.LinkCriteria.AddCondition("tbs_panel", ConditionOperator.Equal, panelType.Id);


                EntityCollection accessories = service.RetrieveMultiple(query);
                tracingService.Trace($"accessories count: {accessories.Entities.Count}");
                #endregion

                #region Get User Info
                QueryExpression userQuery = new QueryExpression("systemuser");
                userQuery.ColumnSet = new ColumnSet(false);
                userQuery.Criteria.AddCondition("systemuserid", ConditionOperator.Equal, context.InitiatingUserId);
                LinkEntity teretory = userQuery.AddLink("territory", "territoryid", "territoryid");
                teretory.EntityAlias = "teretory";
                teretory.Columns.AddColumn("name");
                LinkEntity parentteretory = teretory.AddLink("territory", "parentterritoryid", "territoryid", JoinOperator.LeftOuter);
                parentteretory.EntityAlias = "parentteretory";
                parentteretory.Columns.AddColumn("name");

                Entity user = service.RetrieveMultiple(userQuery).Entities.FirstOrDefault();
                tracingService.Trace($"User: {user?.Id}");
                bool isUSA = false;

                if (user != null)
                {
                    var territory =
                        user.GetAttributeValue<AliasedValue>("teretory.name")?.Value as string;

                    var parent =
                        user.GetAttributeValue<AliasedValue>("parentteretory.name")?.Value as string;

                    isUSA =
                        territory == "USA" ||
                        parent == "USA";
                }
                #endregion

                #region GetTier
                int multiplier = 100;

                QueryExpression tierQuery = new QueryExpression("tbs_tier");
                tierQuery.ColumnSet.AddColumn("tbs_multiplier");
                tierQuery.Criteria.AddCondition("tbs_name", ConditionOperator.Equal, "Tier1");
                tierQuery.Criteria.AddCondition("tbs_type", ConditionOperator.Equal, 1);

                Entity tierEnt = service.RetrieveMultiple(tierQuery).Entities.FirstOrDefault();
                tracingService.Trace($"tier entity: {tierEnt?.Id}");
                if (tierEnt != null)
                {
                    multiplier = tierEnt.GetAttributeValue<int>("tbs_multiplier");
                }
                #endregion

                #region Get Opportunity Product Colors

                const int FINISH_INTERIOR_MATCH = 2;
                const int FINISH_EXTERIOR_MATCH = 3;

                EntityReference interiorColor;
                EntityReference exteriorColor;

                if (effectiveValues != null)
                {
                    // Update (PreOperation): use the new values passed in
                    interiorColor = effectiveValues.GetAttributeValue<EntityReference>("tbs_interiorcolor");
                    exteriorColor = effectiveValues.GetAttributeValue<EntityReference>("tbs_exteriorcolor");

                    // If a color attribute is in neither the target nor the pre-image,
                    // it wasn't changed, so read the saved value.
                    if (!effectiveValues.Contains("tbs_interiorcolor") || !effectiveValues.Contains("tbs_exteriorcolor"))
                    {
                        Entity saved = service.Retrieve("opportunityproduct", opportunityProductId,
                            new ColumnSet("tbs_interiorcolor", "tbs_exteriorcolor"));

                        if (!effectiveValues.Contains("tbs_interiorcolor"))
                            interiorColor = saved.GetAttributeValue<EntityReference>("tbs_interiorcolor");
                        if (!effectiveValues.Contains("tbs_exteriorcolor"))
                            exteriorColor = saved.GetAttributeValue<EntityReference>("tbs_exteriorcolor");
                    }
                }

                else
                {
                    // Create (PostOperation): saved record already has the values
                    Entity oppProduct = service.Retrieve(
                        "opportunityproduct",
                        opportunityProductId,
                        new ColumnSet("tbs_interiorcolor", "tbs_exteriorcolor"));

                    interiorColor = oppProduct.GetAttributeValue<EntityReference>("tbs_interiorcolor");
                    exteriorColor = oppProduct.GetAttributeValue<EntityReference>("tbs_exteriorcolor");
                }
                string interiorColorCode = GetColorCode(service, interiorColor);
                string exteriorColorCode = GetColorCode(service, exteriorColor);
                tracingService.Trace("InteriorColorCode=" + (interiorColorCode ?? "NULL") +
                                     ", ExteriorColorCode=" + (exteriorColorCode ?? "NULL"));
                #endregion

                #region Create Accessories
                foreach (Entity accessory in accessories.Entities)
                {
                    Entity panelAccessory = new Entity("tbs_opppanelaccessory");
                    panelAccessory["tbs_opportunityproduct"] = new EntityReference("opportunityproduct", opportunityProductId);
                    panelAccessory["tbs_paneltype"] = panelType;
                    panelAccessory["tbs_panelthickness"] = panelThickness;
                    panelAccessory["tbs_accessory"] = accessory.ToEntityReference();
                    panelAccessory["tbs_category"] = tierEnt.ToEntityReference();
                    panelAccessory["tbs_isquantitycalculated"] = accessory.Contains("rule.tbs_ruleclass") && accessory.GetAttributeValue<AliasedValue>("rule.tbs_ruleclass").Value != null ? true : false;
                    panelAccessory["transactioncurrencyid"] = currencyIsoCode != null ? new EntityReference("transactioncurrency", currencyIsoCode.id) : null;
                    var unit = accessory.GetAttributeValue<AliasedValue>("pricing.tbs_unit")?.Value as EntityReference;
                    var price = accessory.GetAttributeValue<AliasedValue>("pricing.tbs_price")?.Value as Money;
                    OptionSetValue finish = accessory.GetAttributeValue<AliasedValue>("pricing.tbs_finish")?.Value as OptionSetValue;
                    EntityReference colorToSet = null;
                    string colorCode = null;

                    if (finish != null)
                    {
                        if (finish.Value == FINISH_INTERIOR_MATCH)
                        {
                            colorToSet = interiorColor;
                            colorCode = interiorColorCode;
                        }
                        else if (finish.Value == FINISH_EXTERIOR_MATCH)
                        {
                            colorToSet = exteriorColor;
                            colorCode = exteriorColorCode;
                        }
                    }

                    panelAccessory["tbs_color"] = colorToSet;

                    string partNumber = accessory.GetAttributeValue<string>("tbs_salesid");
                    panelAccessory["tbs_salesid"] = BuildAccessorySalesId(partNumber, colorCode);
                    tracingService.Trace("Sales ID=" + panelAccessory["tbs_salesid"]);

                    //decimal currencyMultiplier = 1;

                    //if (currencyIsoCode != null && currencyIsoCode.isoCode == "CAD" && accessory.Contains("pricing.tbs_canadacustomermargin"))
                    //{
                    //    currencyMultiplier = accessory.GetAttributeValue<AliasedValue>("pricing.tbs_canadacustomermargin")?.Value as decimal? ?? 1;
                    //}

                    panelAccessory["tbs_unit"] = unit;

                    //if (price != null)
                    //{
                    //    panelAccessory["tbs_unitprice"] = new Money(currencyIsoCode.exchangeRate * price.Value * currencyMultiplier * multiplier / 100m);
                    //}

                    //decimal rate = currencyIsoCode?.exchangeRate ?? 1m;

                    //if (price != null)
                    //{
                    //    decimal unitPrice = price.Value * rate * multiplier / 100m;
                    //    panelAccessory["tbs_unitprice"] = new Money(unitPrice);
                    //    tracingService.Trace($"Unit price: price={price.Value}, rate={rate}, tier={multiplier} => {unitPrice}");
                    //}
                    var cadPrice = accessory.GetAttributeValue<AliasedValue>("pricing.tbs_canadacustomerprice")?.Value as Money;
                    decimal? cadMargin = accessory.GetAttributeValue<AliasedValue>("pricing.tbs_canadacustomermargin")?.Value as decimal?;

                    bool isCad = currencyIsoCode != null &&
                                 string.Equals(currencyIsoCode.isoCode, "CAD", StringComparison.OrdinalIgnoreCase);

                    decimal? basePrice = null;

                    if (isCad)
                    {
                        // CAD price list: the margin IS the conversion, so no exchange rate
                        if (cadPrice != null)
                            basePrice = cadPrice.Value;
                        else if (price != null && cadMargin.HasValue)
                            basePrice = price.Value * cadMargin.Value;
                        else if (price != null)
                            basePrice = price.Value * currencyIsoCode.exchangeRate;
                    }
                    else if (price != null)
                    {
                        decimal rate = currencyIsoCode?.exchangeRate ?? 1m;
                        basePrice = price.Value * rate;
                    }

                    if (basePrice.HasValue)
                    {
                        decimal unitPrice = basePrice.Value * multiplier / 100m;
                        panelAccessory["tbs_unitprice"] = new Money(unitPrice);
                        tracingService.Trace($"Unit price: isCad={isCad}, price={price?.Value}, cadPrice={cadPrice?.Value}, margin={cadMargin}, tier={multiplier} => {unitPrice}");
                    }

                    Guid panelAccesId = service.Create(panelAccessory);
                    tracingService.Trace("accesory created" + panelAccesId);
                }

                #endregion
            }
            catch (Exception ex)
            {
                tracingService.Trace($"CreatePanelAccessoryAndTrim Error : {ex}");
                throw new InvalidPluginExecutionException("Error occurred while creating Panel Accessory and Panel Trim records.", ex);
            }
        }
        private void CreatePanelTrims(IOrganizationService service, Guid opportunityProductId, EntityReference panelType, EntityReference panelThickness, Currency currencyIsoCode, Entity effectiveValues = null)
        {
            try
            {
                QueryExpression query = new QueryExpression("tbs_trim");
                //query.ColumnSet.AddColumns("tbs_trimid", "tbs_name", "tbs_unit");
                query.ColumnSet.AddColumns("tbs_trimid", "tbs_name", "tbs_trimpricing", "tbs_salesid");

                LinkEntity query_tbs_trim_tbs_thickness = query.AddLink("tbs_trim_tbs_thickness", "tbs_trimid", "tbs_trimid");
                query_tbs_trim_tbs_thickness.LinkCriteria.AddCondition("tbs_thicknessid", ConditionOperator.Equal, panelThickness.Id);

                LinkEntity cat = query.AddLink("tbs_itemcategory", "tbs_itemcategory", "tbs_itemcategoryid", JoinOperator.LeftOuter);
                cat.EntityAlias = "cat";

                LinkEntity rule = cat.AddLink("tbs_trimrules", "tbs_itemcategoryid", "tbs_category", JoinOperator.LeftOuter);
                rule.EntityAlias = "rule";
                rule.Columns.AddColumn("tbs_ruleclass");
                rule.LinkCriteria.AddCondition("tbs_panel", ConditionOperator.Equal, panelType.Id);

                const int FINISH_INTERIOR_MATCH = 2;
                const int FINISH_EXTERIOR_MATCH = 3;

                Entity opportunityProduct = service.Retrieve("opportunityproduct", opportunityProductId, new ColumnSet("tbs_exteriorcolor", "tbs_interiorcolor", "tbs_exteriorfinish", "tbs_interiorfinish", "tbs_exteriorgauge", "tbs_interiorgauge", "tbs_exterioremboss", "tbs_interioremboss"));

                if (effectiveValues != null)
                {
                    foreach (var attribute in effectiveValues.Attributes)
                    {
                        opportunityProduct[attribute.Key] = attribute.Value;
                    }
                }

                EntityReference exteriorColor = opportunityProduct.GetAttributeValue<EntityReference>("tbs_exteriorcolor");
                EntityReference interiorColor = opportunityProduct.GetAttributeValue<EntityReference>("tbs_interiorcolor");

                EntityReference exteriorGauge = opportunityProduct.GetAttributeValue<EntityReference>("tbs_exteriorgauge");
                EntityReference interiorGauge = opportunityProduct.GetAttributeValue<EntityReference>("tbs_interiorgauge");

                EntityReference exteriorFinish = opportunityProduct.GetAttributeValue<EntityReference>("tbs_exteriorfinish");
                EntityReference interiorFinish = opportunityProduct.GetAttributeValue<EntityReference>("tbs_interiorfinish");

                OptionSetValue exteriorEmbossed = opportunityProduct.GetAttributeValue<OptionSetValue>("tbs_exterioremboss");
                OptionSetValue interiorEmbossed = opportunityProduct.GetAttributeValue<OptionSetValue>("tbs_interioremboss");

                EntityCollection trims = service.RetrieveMultiple(query);

                foreach (Entity trim in trims.Entities)
                {
                    //tracingService.Trace($"Trim Exists? : {trim.Contains("tbs_unit").ToString()}");

                    EntityReference trimPricingRef = trim.GetAttributeValue<EntityReference>("tbs_trimpricing");

                    EntityReference unit = null;
                    EntityReference colorToSet = null;
                    EntityReference gaugeToSet = null;
                    EntityReference finishToSet = null;

                    bool isEmbossed = false;
                    const int EMBOSS_YES = 1;

                    if (trimPricingRef != null)
                    {
                        Entity trimPricing = service.Retrieve(
                            "tbs_trimpricing",
                            trimPricingRef.Id,
                            new ColumnSet("tbs_unit", "tbs_finish")
                        );

                        unit = trimPricing.GetAttributeValue<EntityReference>("tbs_unit");

                        OptionSetValue finish = trimPricing.GetAttributeValue<OptionSetValue>("tbs_finish");

                        if (finish != null)
                        {
                            if (finish.Value == FINISH_INTERIOR_MATCH)
                            {
                                colorToSet = interiorColor;
                                gaugeToSet = interiorGauge;
                                finishToSet = interiorFinish;
                                isEmbossed = interiorEmbossed != null && interiorEmbossed.Value == EMBOSS_YES;
                            }
                            else if (finish.Value == FINISH_EXTERIOR_MATCH)
                            {
                                colorToSet = exteriorColor;
                                gaugeToSet = exteriorGauge;
                                finishToSet = exteriorFinish;
                                isEmbossed = exteriorEmbossed != null && exteriorEmbossed.Value == EMBOSS_YES;
                            }
                        }
                    }
                    string gaugeCode = GetMasterCode(service, gaugeToSet, "tbs_code");

                    string finishCode = GetMasterCode(service, finishToSet, "tbs_code");

                    string colorCode = GetMasterCode(service, colorToSet, "tbs_code");

                    string trimNumber = trim.GetAttributeValue<string>("tbs_salesid");

                    string salesId = GenerateTrimSalesId(trimNumber, gaugeCode, finishCode, colorCode, isEmbossed);

                    Entity panelTrim = new Entity("tbs_opppaneltrim");
                    panelTrim["tbs_opportunityproduct"] = new EntityReference("opportunityproduct", opportunityProductId);
                    panelTrim["tbs_paneltype"] = panelType;
                    panelTrim["tbs_panelthickness"] = panelThickness;
                    //panelTrim["tbs_unit"] = trim.Contains("tbs_unit") ? trim.GetAttributeValue<EntityReference>("tbs_unit") : null;
                    panelTrim["tbs_unit"] = unit;
                    panelTrim["tbs_trim"] = trim.ToEntityReference();
                    panelTrim["tbs_iscustomtrim"] = false;
                    panelTrim["transactioncurrencyid"] = currencyIsoCode != null ? new EntityReference("transactioncurrency", currencyIsoCode.id) : null;
                    panelTrim["tbs_isquantitycalculated"] = trim.Contains("rule.tbs_ruleclass") && trim.GetAttributeValue<AliasedValue>("rule.tbs_ruleclass").Value != null ? true : false;
                    panelTrim["tbs_color"] = colorToSet;
                    panelTrim["tbs_salesid"] = salesId;

                    Guid trimId = service.Create(panelTrim);
                    tracingService.Trace("trim created" + trimId);
                }
            }
            catch (Exception ex)
            {
                tracingService.Trace($"CreatePanelAccessoryAndTrim Error : {ex}");
                throw new InvalidPluginExecutionException("Error occurred while creating Panel Accessory and Panel Trim records.", ex);
            }
        }
        private string GetMasterCode(IOrganizationService service, EntityReference masterReference, string codeField)
        {
            if (masterReference == null)
            {
                return null;
            }

            Entity master = service.Retrieve(masterReference.LogicalName, masterReference.Id, new ColumnSet(codeField));

            return master.GetAttributeValue<string>(codeField);
        }
        private string GenerateTrimSalesId(string trimNumber, string gaugeCode, string finishCode, string colorCode, bool isEmbossed)
        {
            if (string.IsNullOrWhiteSpace(trimNumber) || string.IsNullOrWhiteSpace(gaugeCode) || string.IsNullOrWhiteSpace(finishCode) || string.IsNullOrWhiteSpace(colorCode))
            {
                return null;
            }

            string formattedColorCode = colorCode.Trim().TrimEnd('0');

            if (string.IsNullOrWhiteSpace(formattedColorCode))
            {
                return null;
            }

            string salesId = string.Join("-", trimNumber.Trim(), gaugeCode.Trim(), finishCode.Trim(), formattedColorCode);

            if (isEmbossed)
            {
                salesId += "-EM";
            }

            return salesId;
        }
        private string CalculatePanelTrimSalesId(IOrganizationService service, EntityReference trimRef, EntityReference trimColor, Entity opportunityProduct)
        {
            if (trimRef == null || opportunityProduct == null)
                return null;

            if (trimColor == null)
                return null;

            const int FINISH_INTERIOR_MATCH = 2;
            const int FINISH_EXTERIOR_MATCH = 3;

            Entity trim = service.Retrieve("tbs_trim", trimRef.Id, new ColumnSet("tbs_name", "tbs_trimpricing", "tbs_salesid"));

            string trimNumber = trim.GetAttributeValue<string>("tbs_salesid");

            EntityReference trimPricingRef = trim.GetAttributeValue<EntityReference>("tbs_trimpricing");

            if (trimPricingRef == null)
                return null;

            Entity trimPricing = service.Retrieve("tbs_trimpricing", trimPricingRef.Id, new ColumnSet("tbs_finish"));

            OptionSetValue finishRule = trimPricing.GetAttributeValue<OptionSetValue>("tbs_finish");

            if (finishRule == null)
                return null;

            EntityReference gaugeToSet = null;
            EntityReference finishToSet = null;
            bool isEmbossed = false;

            if (finishRule.Value == FINISH_INTERIOR_MATCH)
            {
                gaugeToSet = opportunityProduct.GetAttributeValue<EntityReference>("tbs_interiorgauge");

                finishToSet = opportunityProduct.GetAttributeValue<EntityReference>("tbs_interiorfinish");

                isEmbossed = opportunityProduct.GetAttributeValue<bool>("tbs_interioremboss");
            }
            else if (finishRule.Value == FINISH_EXTERIOR_MATCH)
            {
                gaugeToSet = opportunityProduct.GetAttributeValue<EntityReference>("tbs_exteriorgauge");

                finishToSet = opportunityProduct.GetAttributeValue<EntityReference>("tbs_exteriorfinish");

                isEmbossed = opportunityProduct.GetAttributeValue<bool>("tbs_exterioremboss");
            }
            else
            {
                return null;
            }

            string gaugeCode = GetMasterCode(service, gaugeToSet, "tbs_code");

            string finishCode = GetMasterCode(service, finishToSet, "tbs_code");

            string colorCode = GetMasterCode(service, trimColor, "tbs_code");

            return GenerateTrimSalesId(trimNumber, gaugeCode, finishCode, colorCode, isEmbossed);
        }
        private void UpdatePanelAccessQty(IOrganizationService service, Guid oppProdId)
        {
            tracingService.Trace("Opportunity ProductId = " + oppProdId.ToString());

            OrganizationRequest customApiRequest = new OrganizationRequest("tbs_CalculateAccessoryQty");

            customApiRequest["tbs_oppProduct"] = oppProdId;

            OrganizationResponse customApiResponse = service.Execute(customApiRequest);
        }
        private void UpdatePanelTrimQty(IOrganizationService service, Guid oppProdId)
        {
            tracingService.Trace("Opportunity ProductId = " + oppProdId.ToString());

            OrganizationRequest customApiRequest = new OrganizationRequest("tbs_CalculateTrimQty");

            customApiRequest["tbs_oppProduct"] = oppProdId;

            OrganizationResponse customApiResponse = service.Execute(customApiRequest);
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

    }
}