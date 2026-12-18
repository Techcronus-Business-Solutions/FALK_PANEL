using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Falk_Plugins
{
    public class ProductColorSyncPlugin : PluginBase
    {
        public ProductColorSyncPlugin() : base(typeof(ProductColorSyncPlugin)) { }

        protected override void ExecuteCrmPlugin(LocalPluginContext localcontext)
        {
            if (localcontext == null)
                throw new ArgumentNullException(nameof(localcontext));

            IPluginExecutionContext context = localcontext.PluginExecutionContext;
            IOrganizationService service = localcontext.OrganizationService;
            ITracingService tracingService = localcontext.TracingService;

            if (context.MessageName != CONST_UPDATE || context.Stage != PostOperation)
                return;

            if (!context.InputParameters.Contains(CONST_TARGETENTITY) ||
                !(context.InputParameters[CONST_TARGETENTITY] is Entity))
                return;

            Entity target = (Entity)context.InputParameters[CONST_TARGETENTITY];

            // Pick the child tables based on which entity fired the plugin
            string parentLookup, accessoryEntity, trimEntity;
            switch (target.LogicalName)
            {
                case "opportunityproduct":
                    parentLookup = "tbs_opportunityproduct";
                    accessoryEntity = "tbs_opppanelaccessory";
                    trimEntity = "tbs_opppaneltrim";
                    break;
                case "quotedetail":
                    parentLookup = "tbs_quoteproduct";
                    accessoryEntity = "tbs_quotepanelaccessory";
                    trimEntity = "tbs_quotepaneltrim";
                    break;
                case "salesorderdetail":
                    parentLookup = "tbs_orderproduct";
                    accessoryEntity = "tbs_orderpanelaccessory";
                    trimEntity = "tbs_orderpaneltrim";
                    break;
                default:
                    return;
            }

            if (!target.Contains("tbs_interiorcolor") && !target.Contains("tbs_exteriorcolor"))
                return;

            if (!context.PreEntityImages.Contains("PreImage"))
                throw new InvalidPluginExecutionException("PreImage is not registered on this step.");

            try
            {
                Entity pre = context.PreEntityImages["PreImage"];

                EntityReference oldInterior = pre.GetAttributeValue<EntityReference>("tbs_interiorcolor");
                EntityReference oldExterior = pre.GetAttributeValue<EntityReference>("tbs_exteriorcolor");

                EntityReference newInterior = target.Contains("tbs_interiorcolor")
                    ? target.GetAttributeValue<EntityReference>("tbs_interiorcolor") : oldInterior;
                EntityReference newExterior = target.Contains("tbs_exteriorcolor")
                    ? target.GetAttributeValue<EntityReference>("tbs_exteriorcolor") : oldExterior;

                bool interiorChanged = target.Contains("tbs_interiorcolor") && !SameRef(oldInterior, newInterior);
                bool exteriorChanged = target.Contains("tbs_exteriorcolor") && !SameRef(oldExterior, newExterior);

                tracingService.Trace("InteriorChanged=" + interiorChanged + ", ExteriorChanged=" + exteriorChanged);

                if (!interiorChanged && !exteriorChanged)
                    return;

                int acc = UpdateChildColors(service, tracingService, accessoryEntity, parentLookup, target.Id,
                    interiorChanged, oldInterior, newInterior, exteriorChanged, oldExterior, newExterior);
                tracingService.Trace("Accessories updated: " + acc);

                int trim = UpdateChildColors(service, tracingService, trimEntity, parentLookup, target.Id,
                    interiorChanged, oldInterior, newInterior, exteriorChanged, oldExterior, newExterior);
                tracingService.Trace("Trims updated: " + trim);
            }
            catch (Exception ex)
            {
                tracingService.Trace("ProductColorSync Error : " + ex);
                throw new InvalidPluginExecutionException("Error occurred while updating accessory/trim colors.", ex);
            }
        }

        private int UpdateChildColors(
            IOrganizationService service, ITracingService tracingService,
            string childEntity, string parentLookup, Guid parentId,
            bool interiorChanged, EntityReference oldInterior, EntityReference newInterior,
            bool exteriorChanged, EntityReference oldExterior, EntityReference newExterior)
        {
            QueryExpression query = new QueryExpression(childEntity);
            query.ColumnSet.AddColumn("tbs_color");
            query.Criteria.AddCondition(parentLookup, ConditionOperator.Equal, parentId);
            query.Criteria.AddCondition("tbs_color", ConditionOperator.NotNull);

            EntityCollection children = service.RetrieveMultiple(query);
            int count = 0;

            foreach (Entity child in children.Entities)
            {
                EntityReference current = child.GetAttributeValue<EntityReference>("tbs_color");
                if (current == null) continue;

                EntityReference replacement;

                if (interiorChanged && oldInterior != null && current.Id == oldInterior.Id)
                    replacement = newInterior;
                else if (exteriorChanged && oldExterior != null && current.Id == oldExterior.Id)
                    replacement = newExterior;
                else
                    continue;

                Entity upd = new Entity(childEntity, child.Id);
                upd["tbs_color"] = replacement;   // null if the parent color was cleared
                service.Update(upd);
                count++;

                tracingService.Trace(childEntity + " " + child.Id + " color " + current.Id + " -> " +
                                     (replacement != null ? replacement.Id.ToString() : "NULL"));
            }

            return count;
        }

        private static bool SameRef(EntityReference a, EntityReference b)
        {
            if (a == null && b == null) return true;
            if (a == null || b == null) return false;
            return a.Id == b.Id;
        }
    }
}