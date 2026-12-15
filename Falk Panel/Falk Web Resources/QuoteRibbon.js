if (typeof Falk === "undefined") {
    Falk = {
        __namespace: true,
    };
}
if (typeof $ === "undefined") {
    $ = parent.$;
    Jquery = parent.Jquery;
}

Falk.QuoteRibbon = {

    CloneQuote: function (primaryControl) {

        const quoteId = primaryControl.data.entity.getId().replace(/[{}]/g, "");

        Xrm.Utility.showProgressIndicator("Cloning Quote...");

        const request = {

            entity: {
                entityType: "quote",
                id: quoteId
            },

            getMetadata: function () {
                return {
                    boundParameter: "entity",
                    parameterTypes: {
                        entity: {
                            typeName: "mscrm.quote",
                            structuralProperty: 5
                        }
                    },
                    operationType: 0,
                    operationName: "tbs_CloneQuote"
                };
            }
        };

        Xrm.WebApi.execute(request)
            .then(function (response) {

                console.log("Response Status:", response.status);

                if (!response.ok) {
                    throw new Error("Clone Quote API failed.");
                }

                if (response.status === 204) {
                    throw new Error("API returned no content. Verify Response Property configuration.");
                }

                return response.json();
            })
            .then(function (responseBody) {

                console.log("API Response:", responseBody);

                var newQuoteId = responseBody["ClonedQuoteId"];

                if (!newQuoteId) {
                    throw new Error("NewQuoteId not returned from API.");
                }

                Xrm.Utility.closeProgressIndicator();

                var entityFormOptions = {
                    entityName: "quote",
                    entityId: newQuoteId
                };

                Xrm.Navigation.openForm(entityFormOptions);
            })
            .catch(function (error) {

                console.error(error);

                Xrm.Utility.closeProgressIndicator();

                Xrm.Navigation.openErrorDialog({
                    message: error.message
                });
            });
    },

    HasResubmitRole: function () {
        var roles = Xrm.Utility.getGlobalContext().userSettings.roles;
        var hasAccess = false;

        roles.forEach(function (role) {
            if (role.name && role.name.toLowerCase() === "quote approval resubmission") {
                hasAccess = true;
            }
        });
        return hasAccess;
    },

    CanResubmit: function (primaryControl) {
        if (!Falk.QuoteRibbon.HasResubmitRole()) {
            return false;
        }

        if (!primaryControl || !primaryControl.getAttribute) {
            return false;
        }

        var approvalAttribute = primaryControl.getAttribute("tbs_quoteapprovalstatus");

        if (!approvalAttribute) {
            return false;
        }

        var approvalStatus = approvalAttribute.getValue();

        var rejectedStatus = 3;

        return approvalStatus === rejectedStatus;
    },

    ResubmitForApproval: async function (primaryControl) {
        try {
            if (!Falk.QuoteRibbon.CanResubmit(primaryControl)) {
                await Xrm.Navigation.openAlertDialog({
                    text: "You are not authorized to resubmit this quotation, or the quotation is not rejected."
                });
                return;
            }

            var confirmation = await Xrm.Navigation.openConfirmDialog({
                title: "Resubmit for Approval",
                text: "Are you sure you want to resubmit this quotation for approval?",
                confirmButtonLabel: "Resubmit",
                cancelButtonLabel: "Cancel"
            });

            if (!confirmation.confirmed) {
                return;
            }

            Xrm.Utility.showProgressIndicator("Resubmitting quotation for approval...");

            var quoteId = primaryControl.data.entity.getId().replace(/[{}]/g, "");

            var updateData = {
                tbs_resubmitapproval: true
            };

            await Xrm.WebApi.updateRecord("quote", quoteId, updateData);

            Xrm.Utility.closeProgressIndicator();

            await Xrm.Navigation.openAlertDialog({
                text: "Quotation has been resubmitted for approval successfully."
            });

            await primaryControl.data.refresh(false);

            primaryControl.ui.refreshRibbon();
        } catch (error) {

            Xrm.Utility.closeProgressIndicator();

            console.error("Resubmit Approval Error:", error);

            await Xrm.Navigation.openErrorDialog({
                message: error.message
            });
        }
    }
};