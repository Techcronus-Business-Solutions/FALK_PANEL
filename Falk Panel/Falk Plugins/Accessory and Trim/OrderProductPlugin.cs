using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Activities.Expressions;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Falk_Plugins.Accessory_and_Trim
{
    public class OrderProductPlugin : PluginBase
    {
        public OrderProductPlugin() : base(typeof(OrderProductPlugin)) { }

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
                    if (targetEntity.LogicalName == "salesorderdetail")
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

                                    EntityReference panelThickness = targetEntity.GetAttributeValue<EntityReference>("tbs_panelthickness");
                                    EntityReference panelType = targetEntity.GetAttributeValue<EntityReference>("productid");
                                    EntityReference currencyref = targetEntity.GetAttributeValue<EntityReference>("transactioncurrencyid");

                                    tracingService.Trace("PanelThickness=" + (panelThickness == null ? "NULL" : panelThickness.Id.ToString()));
                                    tracingService.Trace("PanelType=" + (panelType == null ? "NULL" : panelType.Id.ToString()));
                                    tracingService.Trace("CurrencyRef=" + (currencyref == null ? "NULL" : currencyref.Id.ToString()));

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
                                Guid orderProductId = targetEntity.Id;
                                tracingService.Trace("Order ProductId = " + orderProductId.ToString());
                                UpdatePanelTrimQty(service, orderProductId);
                                UpdatePanelAccessQty(service, orderProductId);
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

                                Guid orderProductId = targetEntity.Id;
                                tracingService.Trace("order ProductId = " + orderProductId.ToString());

                                EntityReference currencyref = targetEntity.Contains("transactioncurrencyid")
                                    ? targetEntity.GetAttributeValue<EntityReference>("transactioncurrencyid")
                                    : (PreImage.Contains("transactioncurrencyid") ? PreImage.GetAttributeValue<EntityReference>("transactioncurrencyid") : null);
                                tracingService.Trace("Currency ref = " + (currencyref != null ? currencyref.Id.ToString() : "null"));
                                Currency currency = currencyref != null ? GetCurrencyExchangeRate(service, currencyref) : null;

                                DeleteorderAssociatedRecords(orderProductId);
                                tracingService.Trace("delete");

                                // New values = pre-image overlaid with target, so the NEW colors are used
                                Entity effective = new Entity("salesorderdetail");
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
                    else if (targetEntity.LogicalName == "tbs_orderpanelaccessory")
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
                                targetEntity = service.Retrieve("tbs_orderpanelaccessory", targetEntity.Id, new ColumnSet("tbs_orderproduct"));
                                Guid orderProductId = targetEntity.Contains("tbs_orderproduct") ? targetEntity.GetAttributeValue<EntityReference>("tbs_orderproduct").Id : Guid.Empty;
                                UpdatePanelAccessQty(service, orderProductId);
                            }
                            catch (Exception ex)
                            {
                                throw new InvalidPluginExecutionException(ex.Message);
                            }
                        }
                    }
                    else if (targetEntity.LogicalName == "tbs_orderpaneltrim")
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
                                targetEntity = service.Retrieve("tbs_orderpaneltrim", targetEntity.Id, new ColumnSet("tbs_orderproduct"));

                                Guid orderProductId = targetEntity.Contains("tbs_orderproduct") ? targetEntity.GetAttributeValue<EntityReference>("tbs_orderproduct").Id : Guid.Empty;
                                tracingService.Trace("order ProductId = " + orderProductId.ToString());

                                UpdatePanelTrimQty(service, orderProductId);
                                UpdatePanelAccessQty(service, orderProductId);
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
                    if (targetEntity.LogicalName == "salesorderdetail")
                    {
                        if (context.MessageName == CONST_DELETE && context.Stage == PreOperation)
                        {
                            Guid orderProductId = targetEntity.Id;
                            tracingService.Trace("order ProductId = " + orderProductId.ToString());
                            DeleteorderAssociatedRecords(orderProductId);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                tracingService.Trace($"Create Order Product Panel Accessory and Panel Trim Error : {ex}");
                throw new InvalidPluginExecutionException("Error occurred while creating Panel Accessory and Panel Trim records for Order Product.", ex);
            }
        }

        private void DeleteorderAssociatedRecords(Guid orderProductId)
        {
            //Delete all line items related to order prod
            QueryExpression queryLineItem = new QueryExpression("tbs_orderlineitem");
            queryLineItem.ColumnSet.AllColumns = false;
            queryLineItem.Criteria.AddCondition("tbs_orderproduct", ConditionOperator.Equal, orderProductId);
            EntityCollection lineItems = service.RetrieveMultiple(queryLineItem);

            foreach (Entity lineItem in lineItems.Entities)
            {
                service.Delete("tbs_orderlineitem", lineItem.Id);
            }

            //Delete all accessories related to order prod
            QueryExpression queryAccess = new QueryExpression("tbs_orderpanelaccessory");
            queryAccess.ColumnSet.AllColumns = false;
            queryAccess.Criteria.AddCondition("tbs_orderproduct", ConditionOperator.Equal, orderProductId);
            EntityCollection accessories = service.RetrieveMultiple(queryAccess);

            foreach (Entity access in accessories.Entities)
            {
                service.Delete("tbs_orderpanelaccessory", access.Id);
            }

            //Delete all trims related to order prod
            QueryExpression queryTrim = new QueryExpression("tbs_orderpaneltrim");
            queryTrim.ColumnSet.AllColumns = false;
            queryTrim.Criteria.AddCondition("tbs_orderproduct", ConditionOperator.Equal, orderProductId);
            EntityCollection trims = service.RetrieveMultiple(queryTrim);

            foreach (Entity trim in trims.Entities)
            {
                service.Delete("tbs_orderpaneltrim", trim.Id);
            }
        }
        // True only when the attribute is in the target AND differs from the pre-image
        private static bool RefChanged(Entity target, Entity pre, string attribute)
        {
            if (!target.Contains(attribute)) return false;
            return target.GetAttributeValue<EntityReference>(attribute)?.Id
                != pre.GetAttributeValue<EntityReference>(attribute)?.Id;
        }
        //private void CreatePanelAccessories(IOrganizationService service, Guid orderProductId, EntityReference panelType, EntityReference panelThickness, Currency currencyIsoCode)
        //{
        //    try
        //    {
        //        #region List Accessories
        //        QueryExpression query = new QueryExpression("tbs_accessory");
        //        query.ColumnSet.AddColumns("tbs_accessoryid");
        //        LinkEntity pricing = query.AddLink("tbs_accessorypricing", "tbs_accessorypricing", "tbs_accessorypricingid");
        //        pricing.EntityAlias = "pricing";
        //        pricing.Columns.AddColumns("tbs_price", "tbs_unit", "tbs_canadacustomermargin", "tbs_finish");
        //        LinkEntity thickness = query.AddLink("tbs_accessory_tbs_thickness", "tbs_accessoryid", "tbs_accessoryid");
        //        thickness.EntityAlias = "thickness";
        //        thickness.LinkCriteria.AddCondition("tbs_thicknessid", ConditionOperator.Equal, panelThickness.Id);
        //        LinkEntity cat = query.AddLink("tbs_itemcategory", "tbs_itemcategory", "tbs_itemcategoryid", JoinOperator.LeftOuter);
        //        cat.EntityAlias = "cat";

        //        LinkEntity rule = cat.AddLink("tbs_accessoryrules", "tbs_itemcategoryid", "tbs_category", JoinOperator.LeftOuter);
        //        rule.EntityAlias = "rule";
        //        rule.Columns.AddColumn("tbs_ruleclass");
        //        rule.LinkCriteria.AddCondition("tbs_panel", ConditionOperator.Equal, panelType.Id);


        //        EntityCollection accessories = service.RetrieveMultiple(query);
        //        tracingService.Trace($"accessories count: {accessories.Entities.Count}");
        //        #endregion

        //        #region Get User Info
        //        QueryExpression userQuery = new QueryExpression("systemuser");
        //        userQuery.ColumnSet = new ColumnSet(false);
        //        userQuery.Criteria.AddCondition("systemuserid", ConditionOperator.Equal, context.InitiatingUserId);
        //        LinkEntity teretory = userQuery.AddLink("territory", "territoryid", "territoryid");
        //        teretory.EntityAlias = "teretory";
        //        teretory.Columns.AddColumn("name");
        //        LinkEntity parentteretory = teretory.AddLink("territory", "parentterritoryid", "territoryid", JoinOperator.LeftOuter);
        //        parentteretory.EntityAlias = "parentteretory";
        //        parentteretory.Columns.AddColumn("name");

        //        Entity user = service.RetrieveMultiple(userQuery).Entities.FirstOrDefault();
        //        tracingService.Trace($"User: {user?.Id}");
        //        bool isUSA = false;

        //        if (user != null)
        //        {
        //            var territory =
        //                user.GetAttributeValue<AliasedValue>("teretory.name")?.Value as string;

        //            var parent =
        //                user.GetAttributeValue<AliasedValue>("parentteretory.name")?.Value as string;

        //            isUSA =
        //                territory == "USA" ||
        //                parent == "USA";
        //        }
        //        #endregion

        //        #region GetTier
        //        int multiplier = 100;

        //        QueryExpression tierQuery = new QueryExpression("tbs_tier");
        //        tierQuery.ColumnSet.AddColumn("tbs_multiplier");
        //        tierQuery.Criteria.AddCondition("tbs_name", ConditionOperator.Equal, "Tier1");
        //        tierQuery.Criteria.AddCondition("tbs_type", ConditionOperator.Equal, 1);

        //        Entity tierEnt = service.RetrieveMultiple(tierQuery).Entities.FirstOrDefault();
        //        tracingService.Trace($"tier entity: {tierEnt?.Id}");
        //        if (tierEnt != null)
        //        {
        //            multiplier = tierEnt.GetAttributeValue<int>("tbs_multiplier");
        //        }
        //        #endregion

        //        #region Get Order Product Colors
        //        const int FINISH_INTERIOR_MATCH = 2;
        //        const int FINISH_EXTERIOR_MATCH = 3;

        //        Entity orderProduct = service.Retrieve(
        //            "salesorderdetail",
        //            orderProductId,
        //            new ColumnSet("tbs_interiorcolor", "tbs_exteriorcolor"));

        //        EntityReference interiorColor = orderProduct.GetAttributeValue<EntityReference>("tbs_interiorcolor");
        //        EntityReference exteriorColor = orderProduct.GetAttributeValue<EntityReference>("tbs_exteriorcolor");
        //        tracingService.Trace("InteriorColor=" + (interiorColor?.Id.ToString() ?? "NULL") +
        //                             ", ExteriorColor=" + (exteriorColor?.Id.ToString() ?? "NULL"));
        //        #endregion

        //        #region Create Accessories
        //        foreach (Entity accessory in accessories.Entities)
        //        {
        //            Entity panelAccessory = new Entity("tbs_orderpanelaccessory");
        //            panelAccessory["tbs_orderproduct"] = new EntityReference("salesorderdetail", orderProductId);
        //            panelAccessory["tbs_paneltype"] = panelType;
        //            panelAccessory["tbs_panelthickness"] = panelThickness;
        //            panelAccessory["tbs_accessory"] = accessory.ToEntityReference();
        //            panelAccessory["tbs_category"] = tierEnt.ToEntityReference();
        //            panelAccessory["tbs_isquantitycalculated"] = accessory.Contains("rule.tbs_ruleclass") && accessory.GetAttributeValue<AliasedValue>("rule.tbs_ruleclass").Value != null ? true : false;
        //            tracingService.Trace($"currencyIsoCode: {currencyIsoCode.ToString()}");
        //            panelAccessory["transactioncurrencyid"] = currencyIsoCode != null ? new EntityReference("transactioncurrency", currencyIsoCode.id) : null;
        //            tracingService.Trace($"currencyIsoCode: {currencyIsoCode?.isoCode}");

        //            var unit = accessory.GetAttributeValue<AliasedValue>("pricing.tbs_unit")?.Value as EntityReference;
        //            var price = accessory.GetAttributeValue<AliasedValue>("pricing.tbs_price")?.Value as Money;
        //            OptionSetValue finish = accessory.GetAttributeValue<AliasedValue>("pricing.tbs_finish")?.Value as OptionSetValue;
        //            EntityReference colorToSet = null;

        //            if (finish != null)
        //            {
        //                if (finish.Value == FINISH_INTERIOR_MATCH)
        //                    colorToSet = interiorColor;
        //                else if (finish.Value == FINISH_EXTERIOR_MATCH)
        //                    colorToSet = exteriorColor;
        //            }

        //            panelAccessory["tbs_color"] = colorToSet;   // null if no match
        //            tracingService.Trace("Finish=" + (finish?.Value.ToString() ?? "NULL") +
        //                                 ", Color=" + (colorToSet?.Id.ToString() ?? "NULL"));

        //            decimal currencyMultiplier = 1;

        //            if (currencyIsoCode != null && currencyIsoCode.isoCode == "CAD" && accessory.Contains("pricing.tbs_canadacustomermargin"))
        //            {
        //                currencyMultiplier = accessory.GetAttributeValue<AliasedValue>("pricing.tbs_canadacustomermargin")?.Value as decimal? ?? 1;
        //            }
        //            panelAccessory["tbs_unit"] = unit;

        //            if (price != null)
        //            {
        //                panelAccessory["tbs_unitprice"] = new Money(currencyIsoCode.exchangeRate * price.Value * currencyMultiplier * multiplier / 100m);
        //            }

        //            Guid panelAccesId = service.Create(panelAccessory);
        //            tracingService.Trace("accesory created" + panelAccesId);
        //        }

        //        #endregion
        //    }
        //    catch (Exception ex)
        //    {
        //        tracingService.Trace($"CreatePanelAccessoryAndTrim Error : {ex}");
        //        throw new InvalidPluginExecutionException("Error occurred while creating Panel Accessory and Panel Trim records.", ex);
        //    }
        //}
        private void CreatePanelAccessories(IOrganizationService service, Guid orderProductId, EntityReference panelType, EntityReference panelThickness, Currency currencyIsoCode, Entity effectiveValues = null)
        {
            try
            {
                #region Resolve currency from the order product
                Entity odForCurrency = service.Retrieve("salesorderdetail", orderProductId,
                    new ColumnSet("transactioncurrencyid", "salesorderid"));

                EntityReference curRef = odForCurrency.GetAttributeValue<EntityReference>("transactioncurrencyid");

                if (curRef == null)
                {
                    EntityReference orderRef = odForCurrency.GetAttributeValue<EntityReference>("salesorderid");
                    if (orderRef != null)
                    {
                        Entity order = service.Retrieve("salesorder", orderRef.Id, new ColumnSet("transactioncurrencyid"));
                        curRef = order.GetAttributeValue<EntityReference>("transactioncurrencyid");
                    }
                }

                if (curRef != null)
                    currencyIsoCode = GetCurrencyExchangeRate(service, curRef);

                tracingService.Trace($"Currency: {currencyIsoCode?.isoCode}, Rate: {currencyIsoCode?.exchangeRate}");
                #endregion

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

                #region GetTier
                QueryExpression tierQuery = new QueryExpression("tbs_tier");
                tierQuery.ColumnSet.AddColumn("tbs_multiplier");
                tierQuery.Criteria.AddCondition("tbs_name", ConditionOperator.Equal, "Tier1");
                tierQuery.Criteria.AddCondition("tbs_type", ConditionOperator.Equal, 1);

                Entity tierEnt = service.RetrieveMultiple(tierQuery).Entities.FirstOrDefault();
                tracingService.Trace($"tier entity: {tierEnt?.Id}");
                if (tierEnt == null)
                    throw new InvalidPluginExecutionException("Tier1 (Accessory/Trim) record was not found.");

                int multiplier = tierEnt.GetAttributeValue<int>("tbs_multiplier");
                #endregion

                #region Get Order Product Colors
                const int FINISH_INTERIOR_MATCH = 2;
                const int FINISH_EXTERIOR_MATCH = 3;

                EntityReference interiorColor;
                EntityReference exteriorColor;

                if (effectiveValues != null)
                {
                    // Update (PreOperation): use the new values passed in
                    interiorColor = effectiveValues.GetAttributeValue<EntityReference>("tbs_interiorcolor");
                    exteriorColor = effectiveValues.GetAttributeValue<EntityReference>("tbs_exteriorcolor");

                    // A color in neither the target nor the pre-image wasn't changed: read the saved value
                    if (!effectiveValues.Contains("tbs_interiorcolor") || !effectiveValues.Contains("tbs_exteriorcolor"))
                    {
                        Entity saved = service.Retrieve("salesorderdetail", orderProductId,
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
                    Entity orderProduct = service.Retrieve("salesorderdetail", orderProductId,
                        new ColumnSet("tbs_interiorcolor", "tbs_exteriorcolor"));

                    interiorColor = orderProduct.GetAttributeValue<EntityReference>("tbs_interiorcolor");
                    exteriorColor = orderProduct.GetAttributeValue<EntityReference>("tbs_exteriorcolor");
                }

                string interiorColorCode = GetColorCode(service, interiorColor);
                string exteriorColorCode = GetColorCode(service, exteriorColor);
                tracingService.Trace("InteriorColor=" + (interiorColor?.Id.ToString() ?? "NULL") +
                                     ", ExteriorColor=" + (exteriorColor?.Id.ToString() ?? "NULL"));
                tracingService.Trace("InteriorColorCode=" + (interiorColorCode ?? "NULL") +
                                     ", ExteriorColorCode=" + (exteriorColorCode ?? "NULL"));
                #endregion

                #region Create Accessories
                foreach (Entity accessory in accessories.Entities)
                {
                    Entity panelAccessory = new Entity("tbs_orderpanelaccessory");
                    panelAccessory["tbs_orderproduct"] = new EntityReference("salesorderdetail", orderProductId);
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

                    panelAccessory["tbs_unit"] = unit;

                    // ---- Unit price ----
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

        private void CreatePanelTrims(IOrganizationService service, Guid orderProductId, EntityReference panelType, EntityReference panelThickness, Currency currencyIsoCode)
        {
            try
            {
                QueryExpression query = new QueryExpression("tbs_trim");
                query.ColumnSet.AddColumns("tbs_trimid", "tbs_name", "tbs_unit", "tbs_trimpricing");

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

                Entity orderProduct = service.Retrieve("salesorderdetail", orderProductId, new ColumnSet("tbs_exteriorcolor", "tbs_interiorcolor"));

                EntityReference exteriorColor = orderProduct.GetAttributeValue<EntityReference>("tbs_exteriorcolor");
                EntityReference interiorColor = orderProduct.GetAttributeValue<EntityReference>("tbs_interiorcolor");

                EntityCollection trims = service.RetrieveMultiple(query);

                foreach (Entity trim in trims.Entities)
                {
                    EntityReference trimPricingRef = trim.GetAttributeValue<EntityReference>("tbs_trimpricing");

                    EntityReference unit = null;
                    EntityReference colorToSet = null;

                    if (trimPricingRef != null)
                    {
                        Entity trimPricing = service.Retrieve(
                            "tbs_trimpricing",
                            trimPricingRef.Id,
                            new ColumnSet("tbs_unit", "tbs_finish")
                        );

                        OptionSetValue finish = trimPricing.GetAttributeValue<OptionSetValue>("tbs_finish");

                        if (finish != null)
                        {
                            if (finish.Value == FINISH_INTERIOR_MATCH)
                            {
                                colorToSet = interiorColor;
                            }
                            else if (finish.Value == FINISH_EXTERIOR_MATCH)
                            {
                                colorToSet = exteriorColor;
                            }
                        }
                    }

                    Entity panelTrim = new Entity("tbs_orderpaneltrim");
                    panelTrim["tbs_orderproduct"] = new EntityReference("salesorderdetail", orderProductId);
                    panelTrim["tbs_paneltype"] = panelType;
                    panelTrim["tbs_panelthickness"] = panelThickness;
                    panelTrim["tbs_unit"] = trim.Contains("tbs_unit") ? trim.GetAttributeValue<EntityReference>("tbs_unit") : null;
                    panelTrim["tbs_trim"] = trim.ToEntityReference();
                    panelTrim["tbs_iscustomtrim"] = false;
                    panelTrim["transactioncurrencyid"] = currencyIsoCode != null ? new EntityReference("transactioncurrency", currencyIsoCode.id) : null;
                    panelTrim["tbs_isquantitycalculated"] = trim.Contains("rule.tbs_ruleclass") && trim.GetAttributeValue<AliasedValue>("rule.tbs_ruleclass").Value != null ? true : false;
                    panelTrim["tbs_color"] = colorToSet;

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

        private void UpdatePanelAccessQty(IOrganizationService service, Guid orderProductId)
        {
            //tracingService.Trace("Order ProductId = " + orderProductId.ToString());

            OrganizationRequest customApiRequest = new OrganizationRequest("tbs_CalculateOrderAccessoryQty");

            customApiRequest["tbs_orderProduct"] = orderProductId;

            OrganizationResponse customApiResponse = service.Execute(customApiRequest);
        }

        private void UpdatePanelTrimQty(IOrganizationService service, Guid orderProductId)
        {
            tracingService.Trace("Updating Order Panel Trim Quantity");
            tracingService.Trace("Order ProductId = " + orderProductId.ToString());

            OrganizationRequest customApiRequest = new OrganizationRequest("tbs_CalculateOrderTrimQty");

            customApiRequest["tbs_orderProduct"] = orderProductId;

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