using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Falk_Plugins.Pricing_Master
{
    public class ThicknessPlugin : PluginBase
    {
        public ThicknessPlugin() : base(typeof(ThicknessPlugin)) { }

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
                if (context.InputParameters.Contains(CONST_TARGETENTITY) && context.InputParameters[CONST_TARGETENTITY] is Entity)
                {
                    targetEntity = (Entity)context.InputParameters[CONST_TARGETENTITY];
                    if (targetEntity.LogicalName == "tbs_thickness")
                    {
                        // ---------------- CREATE (PreOperation) ----------------
                        if (context.Stage == PreOperation && context.MessageName == CONST_CREATE)
                        {
                            string panelName = GetLookupName(targetEntity, "tbs_product");
                            decimal thicknessNumber = targetEntity.Contains("tbs_thicknessnumber")
                                ? targetEntity.GetAttributeValue<decimal>("tbs_thicknessnumber")
                                : 0m;

                            // Formats 2.50 -> "2.5", 2.00 -> "2"
                            string formattedNumber = thicknessNumber.ToString("G29", CultureInfo.InvariantCulture);

                            string thicknessName = string.IsNullOrWhiteSpace(panelName)
                                ? formattedNumber
                                : $"{panelName} {formattedNumber}".Trim();

                            tracingService.Trace($"Thickness Name: {thicknessName}");
                            targetEntity["tbs_panelcombo"] = thicknessName;
                            targetEntity["tbs_name"] = thicknessName;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                tracingService.Trace("ThicknessPlugin Exception: {0}", ex.ToString());
                throw new InvalidPluginExecutionException($"Error in ThicknessPlugin: {ex.Message}");
            }
        }

        private string GetLookupName(Entity entity, string attributeName)
        {
            if (!entity.Contains(attributeName))
                return string.Empty;

            EntityReference lookup = entity.GetAttributeValue<EntityReference>(attributeName);

            if (lookup == null)
                return string.Empty;

            // If Name is already populated on the EntityReference, use it
            if (!string.IsNullOrWhiteSpace(lookup.Name))
                return lookup.Name;

            // Otherwise retrieve the Product record's primary name attribute
            Entity record = service.Retrieve(
                lookup.LogicalName,
                lookup.Id,
                new ColumnSet("name"));

            return record.GetAttributeValue<string>("name") ?? string.Empty;
        }

        private void InitProperties(LocalPluginContext localcontext)
        {
            context = localcontext.PluginExecutionContext;
            if (context == null)
            {
                throw new InvalidPluginExecutionException("Failed to retrieve Plugin Execution Context !");
            }

            service = localcontext.OrganizationService;
            if (service == null)
            {
                throw new InvalidPluginExecutionException("Failed to retrieve Organization Service !");
            }

            tracingService = localcontext.TracingService;
            if (tracingService == null)
            {
                throw new InvalidPluginExecutionException("Failed to retrieve Tracing Service !");
            }
        }
    }
}