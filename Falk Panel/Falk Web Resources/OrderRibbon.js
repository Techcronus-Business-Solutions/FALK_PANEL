if (typeof Falk === "undefined") {
    Falk = {
        __namespace: true,
    };
}

if (typeof $ === "undefined") {
    $ = parent.$;
    Jquery = parent.Jquery;
}

Falk.OrderRibbon = {

    SubmitOrder: async function (primaryControl) {
        var formContext = primaryControl;
        var orderId = formContext.data.entity.getId();

        if (!orderId) {
            Xrm.Navigation.openAlertDialog({
                text: "Order ID could not be found."
            });
            return;
        }

        var isEmptyField = function (val) {
            if (val === null || val === undefined) {
                return true;
            }
            if (Array.isArray(val)) {
                return val.length === 0;
            }
            if (typeof val === "string") {
                return val.trim() === "";
            }
            return false;
        };

        var customerAttr = formContext.getAttribute("customerid");
        var customerValue = customerAttr ? customerAttr.getValue() : null;

        var missingFields = [];

        if (isEmptyField(customerValue)) {
            missingFields.push("Potential Customer (customerid)");
        }

        var taxAreaValue = null;

        if (!isEmptyField(customerValue)) {
            try {
                var accountId = customerValue[0].id.replace(/[{}]/g, "");
                var accountEntityType = customerValue[0].entityType || "account";

                var accountRecord = await Xrm.WebApi.retrieveRecord(
                    accountEntityType,
                    accountId,
                    "?$select=_tbs_taxarea_value"
                );

                taxAreaValue = accountRecord["_tbs_taxarea_value"] || null;
                console.log("SubmitOrder - Account _tbs_taxarea_value:", taxAreaValue);
            } catch (err) {
                console.log("SubmitOrder - Error fetching Account Tax Area:", err.message);
                Xrm.Navigation.openAlertDialog({
                    title: "Validation Error",
                    text: "Unable to verify Tax Area on the customer record.\n\n" + err.message
                });
                return;
            }
        }

        if (isEmptyField(taxAreaValue)) {
            missingFields.push("Tax Area (on Company)");
        }

        if (missingFields.length > 0) {
            Xrm.Navigation.openAlertDialog({
                title: "Required Fields Missing",
                text: "Please fill the following required fields before submitting the order:\n\n- " + missingFields.join("\n- ")
            });
            return;
        }

        var cleanOrderId = orderId.replace(/[{}]/g, "");

        try {
            var missingAccessoryColor = await Falk.OrderRibbon.CountMissingColor("tbs_orderpanelaccessory", cleanOrderId);
            var missingTrimColor = await Falk.OrderRibbon.CountMissingColor("tbs_orderpaneltrim", cleanOrderId);

            if (missingAccessoryColor > 0 || missingTrimColor > 0) {
                Xrm.Navigation.openAlertDialog({
                    title: "Color Required",
                    text: "Please fill accessory and trim color, it's required."
                });
                return;
            }
        } catch (err) {
            console.log("SubmitOrder - Error checking accessory/trim color:", err.message);
            Xrm.Navigation.openAlertDialog({
                title: "Validation Error",
                text: "Unable to verify accessory and trim colors.\n\n" + err.message
            });
            return;
        }

        orderId = orderId.replace(/[{}]/g, "");

        Xrm.Utility.showProgressIndicator("Submitting Order...");

        var data = {
            statecode: 1
        };

        Xrm.WebApi.updateRecord("salesorder", orderId, data).then(
            function success(result) {

                Xrm.Navigation.openAlertDialog({
                    text: "Order has been successfully submitted."
                }).then(function () {
                    Xrm.Utility.closeProgressIndicator();

                    formContext.data.refresh(false);
                });

            },
            function (error) {
                Xrm.Utility.closeProgressIndicator();

                console.log(error.message);

                Xrm.Navigation.openAlertDialog({
                    text: "Failed to change Order state.\n\n" + error.message
                });
            }
        );
    },
    // Returns the number of records in the given table that belong to this order and have no color
    CountMissingColor: async function (entityName, orderId) {
        var fetchXml =
            "<fetch aggregate='true'>" +
            "  <entity name='" + entityName + "'>" +
            "    <attribute name='" + entityName + "id' alias='cnt' aggregate='count' />" +
            "    <filter>" +
            "      <condition attribute='tbs_color' operator='null' />" +
            "    </filter>" +
            "    <link-entity name='salesorderdetail' from='salesorderdetailid' to='tbs_orderproduct' link-type='inner'>" +
            "      <filter>" +
            "        <condition attribute='salesorderid' operator='eq' value='" + orderId + "' />" +
            "      </filter>" +
            "    </link-entity>" +
            "  </entity>" +
            "</fetch>";

        var result = await Xrm.WebApi.retrieveMultipleRecords(entityName, "?fetchXml=" + encodeURIComponent(fetchXml));
        return result.entities.length > 0 ? (result.entities[0].cnt || 0) : 0;
    },
};