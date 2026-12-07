if (typeof Falk === "undefined") {
    Falk = {
        __namespace: true,
    };
}
if (typeof $ === "undefined") {
    $ = parent.$;
    Jquery = parent.Jquery;
}

Falk.Account = {

    // ---- Country validation config ----
    COUNTRY_FIELD: "address1_country",

    COUNTRY_MAP: {
        AD: "Andorra", AE: "United Arab Emirates", AL: "Albania", AM: "Armenia", AO: "Angola",
        AR: "Argentina", AT: "Austria", AU: "Australia", AZ: "Azerbaijan", BA: "Bosnia and Herzegovina",
        BD: "Bangladesh", BE: "Belgium", BG: "Bulgaria", BH: "Bahrain", BM: "Bermuda",
        BN: "Brunei Darussalam", BO: "Bolivia", BR: "Brazil", BS: "Bahamas", BW: "Botswana",
        CA: "Canada", CH: "Switzerland", CL: "Chile", CM: "Cameroon", CN: "China",
        CO: "Colombia", CR: "Costa Rica", CY: "Cyprus", CZ: "Czechia", DE: "Germany",
        DK: "Denmark", DO: "Dominican Republic", DZ: "Algeria", EC: "Ecuador", EE: "Estonia",
        EG: "Egypt", EL: "Greece", ES: "Spain", ET: "Ethiopia", FI: "Finland",
        FJ: "Fiji Islands", FO: "Faroe Islands", FR: "France", GB: "Great Britain", GE: "Georgia",
        GG: "Guernsey", GH: "Ghana", GL: "Greenland", GT: "Guatemala", HK: "Hong Kong",
        HN: "Honduras", HR: "Croatia", HU: "Hungary", ID: "Indonesia", IE: "Ireland",
        IL: "Israel", IM: "Isle of Man", IN: "India", IS: "Iceland", IT: "Italy",
        JE: "Jersey", JM: "Jamaica", JO: "Jordan", JP: "Japan", KE: "Kenya",
        KH: "Cambodia", KR: "South Korea", KW: "Kuwait", KY: "Cayman Islands", KZ: "Kazakhstan",
        LB: "Lebanon", LI: "Liechtenstein", LK: "Sri Lanka", LT: "Lithuania", LU: "Luxembourg",
        LV: "Latvia", MA: "Morocco", MC: "Monaco", ME: "Montenegro", MG: "Madagascar",
        MK: "North Macedonia", MN: "Mongolia", MO: "Macao", MT: "Malta", MU: "Mauritius",
        MV: "Maldives", MW: "Malawi", MX: "Mexico", MY: "Malaysia", MZ: "Mozambique",
        NA: "Namibia", NG: "Nigeria", NI: "Nothern Ireland", NL: "Netherlands", NO: "Norway",
        NP: "Nepal", NZ: "New Zealand", OM: "Oman", PA: "Panama", PE: "Peru",
        PH: "Philippines", PK: "Pakistan", PL: "Poland", PR: "Puerto Rico", PT: "Portugal",
        PY: "Paraguay", QA: "Qatar", RO: "Romania", RS: "Serbia", RU: "Russia",
        SA: "Saudi Arabia", SB: "Solomon Islands", SE: "Sweden", SG: "Singapore", SI: "Slovenia",
        SK: "Slovakia", SM: "San Marino", SN: "Senegal", ST: "São Tomé and Príncipe", SV: "El Salvador",
        SZ: "Swaziland", TH: "Thailand", TN: "Tunisia", TR: "Türkiye", TT: "Trinidad and Tobago",
        TW: "Taiwan", TZ: "Tanzania", UA: "Ukraine", UG: "Uganda", US: "USA",
        UY: "Uruguay", VG: "British Virgin Islands", VN: "Vietnam", VU: "Vanuatu", WS: "Samoa",
        XK: "Kosovo", ZA: "South Africa", ZM: "Zambia", ZW: "Zimbabwe"
    },

    // Extra common names people may type -> code
    COUNTRY_ALIASES: {
        "UNITED STATES": "US", "UNITED STATES OF AMERICA": "US", "AMERICA": "US",
        "UNITED KINGDOM": "GB", "UK": "GB", "ENGLAND": "GB", "SCOTLAND": "GB", "WALES": "GB",
        "GREECE": "EL", "GR": "EL", "TURKEY": "TR", "SWAZILAND": "SZ", "ESWATINI": "SZ",
        "UAE": "AE", "CZECH REPUBLIC": "CZ", "KOREA": "KR", "REPUBLIC OF KOREA": "KR",
        "NORTHERN IRELAND": "NI", "BRUNEI": "BN", "FIJI": "FJ", "MACAU": "MO",
        "SAO TOME AND PRINCIPE": "ST", "MACEDONIA": "MK"
    },

    // ---- Customer type lock config ----
    CUSTOMER_TYPE_FIELD: "customertypecode",
    CUSTOMER_TYPE_ALLOWED_ROLES: ["System Administrator"],

    // Only System Administrators can edit customertypecode; everyone else is locked
    lockCustomerTypeCode: function (formContext) {
        var control = formContext.getControl(Falk.Account.CUSTOMER_TYPE_FIELD);
        if (control == null) {
            return;
        }

        var allowed = Falk.Account.CUSTOMER_TYPE_ALLOWED_ROLES.map(function (r) { return r.toLowerCase(); });
        var isAllowed = false;
        Xrm.Utility.getGlobalContext().userSettings.roles.forEach(function (role) {
            if (allowed.indexOf(String(role.name).toLowerCase()) !== -1) {
                isAllowed = true;
            }
        });

        control.setDisabled(!isAllowed);
    },

    OnLoad: function (executionContext) {
        var formContext = executionContext.getFormContext();

        Falk.Account.lockCustomerTypeCode(formContext);

        // Country validation
        var countryAttribute = formContext.getAttribute(Falk.Account.COUNTRY_FIELD);
        if (countryAttribute != null) {
            countryAttribute.addOnChange(Falk.Account.OnCountryChange);
            Falk.Account.validateCountry(formContext);
        }
        formContext.data.entity.addOnSave(Falk.Account.OnSave);
    },

    OnCountryChange: function (executionContext) {
        var formContext = executionContext.getFormContext();
        Falk.Account.validateCountry(formContext);
    },

    OnSave: function (executionContext) {
        var formContext = executionContext.getFormContext();
        var isValid = Falk.Account.validateCountry(formContext);
        if (!isValid) {
            executionContext.getEventArgs().preventDefault();
        }
    },

    validateCountry: function (formContext) {
        var notificationId = "country_validation";
        var attribute = formContext.getAttribute(Falk.Account.COUNTRY_FIELD);

        if (attribute == null) {
            return true;
        }

        var control = formContext.getControl(Falk.Account.COUNTRY_FIELD)
            || formContext.getControl("address1_composite_compositionLinkControl_" + Falk.Account.COUNTRY_FIELD)
            || (attribute.controls.getLength() > 0 ? attribute.controls.get(0) : null);

        var showError = function (msg) {
            if (control != null) {
                control.setNotification(msg, notificationId);
            } else {
                formContext.ui.setFormNotification(msg, "ERROR", notificationId);
            }
        };
        var clearError = function () {
            if (control != null) {
                control.clearNotification(notificationId);
            }
            formContext.ui.clearFormNotification(notificationId);
        };

        clearError();

        var value = attribute.getValue();
        if (value == null || String(value).trim() === "") {
            return true;
        }

        var typed = String(value).trim();
        var upper = typed.toUpperCase();

        // Valid only if exactly a code from the list (uppercase)
        if (typed === upper && Falk.Account.COUNTRY_MAP.hasOwnProperty(upper)) {
            return true;
        }

        // Valid code but wrong case, e.g. "us"
        if (Falk.Account.COUNTRY_MAP.hasOwnProperty(upper)) {
            showError("Please use uppercase code: " + upper + " (" + Falk.Account.COUNTRY_MAP[upper] + ")");
            return false;
        }

        // Typed a country name, try to suggest the code
        var suggestion = null;
        if (Falk.Account.COUNTRY_ALIASES.hasOwnProperty(upper)) {
            suggestion = Falk.Account.COUNTRY_ALIASES[upper];
        } else {
            for (var code in Falk.Account.COUNTRY_MAP) {
                if (Falk.Account.COUNTRY_MAP[code].toUpperCase() === upper) {
                    suggestion = code;
                    break;
                }
            }
        }

        if (suggestion) {
            showError("Please add " + suggestion + " (" + Falk.Account.COUNTRY_MAP[suggestion] + ") instead of \"" + typed + "\".");
        } else {
            showError("\"" + typed + "\" is not a valid country code. Please enter a valid code from the allowed list (e.g. US, IN, GB).");
        }
        return false;
    }
};