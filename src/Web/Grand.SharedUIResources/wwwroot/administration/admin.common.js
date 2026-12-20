function setLocation(url) {
    window.location.href = url;
}

//setLocation for an action that changes state: submits a POST form with the antiforgery token,
//because such actions do not answer a GET. The query string of the url still reaches the action.
function postLocation(url) {
    var form = document.createElement("form");
    form.method = "post";
    form.action = url;
    var token = addAntiForgeryToken({}).__RequestVerificationToken;
    if (token) {
        var input = document.createElement("input");
        input.type = "hidden";
        input.name = "__RequestVerificationToken";
        input.value = token;
        form.appendChild(input);
    }
    document.body.appendChild(form);
    form.submit();
}

function showThrobber(message) {
    $('.throbber-header').html(message);
    window.setTimeout(function () {
        $(".throbber").show();
    }, 1000);
}

$(document).ready(function () {
    $('.multi-store-override-option').each(function (k, v) {
        checkOverriddenStoreValue(v, $(v).attr('data-for-input-selector'));
    });
    $('i.help').tooltip();
    //the colour scheme is applied in <head> by admin.theme.js
});

function checkAllOverriddenStoreValue(item) {
    $('.multi-store-override-option').each(function (k, v) {
        $(v).prop('checked', item.checked);
        checkOverriddenStoreValue(v, $(v).attr('data-for-input-selector'));
    });
}

function checkOverriddenStoreValue(obj, selector) {
    var elementsArray = selector.split(",");
    if (!$(obj).is(':checked')) {
        $(selector).attr('disabled', true);
        setWidgetsEnabled(elementsArray, false);
    }
    else {
        $(selector).removeAttr('disabled');
        setWidgetsEnabled(elementsArray, true);
    };
}

// The numeric, date and list widgets of admin.ui.js edit in a second element, so disabling
// the named input alone leaves that one usable (the Kendo widgets behaved the same way).
function setWidgetsEnabled(selectors, enable) {
    $.each(selectors, function (key, value) {
        $(value).each(function () {
            var widget = this.grandNumeric || this.grandDateInput;
            if (widget) {
                widget.enable(enable);
            }
            // Tom Select has no argument, one method each way
            if (this.grandSelect) {
                if (enable) this.grandSelect.enable(); else this.grandSelect.disable();
            }
        });
    });
}

// Only the page's own strip remembers its tab: the one the selected-tab-index input stands in
// front of. A strip inside a pane and the language strip of a localized editor fire this hook
// too, and writing their index into $("#selected-tab-index") reopened the saved form on the
// wrong tab (English, the second language, sent it back to the second page tab).
function tabstrip_on_tab_select(e) {
    var tabs = window.GrandAdmin && window.GrandAdmin.tabs;
    var input = tabs && tabs.indexInputOf ? tabs.indexInputOf((e.sender && e.sender.element) || e.item) : null;
    if (input) {
        $(input).val($(e.item).index());
    }
}


function tabstrip_on_tab_show(e, load) {
    var element = '.k-state-active';
    if (load === undefined) {
        $(e.contentElement).find('[data-role="grid"]').each(function (x) {
            var grid = GrandAdmin.grids.get(this);
            grid.dataSource.page(1);
        });
    }
    else {
        $(element).find('[data-role="grid"]').each(function (x) {
            var grid = GrandAdmin.grids.get(this);
            grid.dataSource.page(1);
        });
    }

}


function display_kendoui_grid_error(e) {
    if (e.errors) {
        if ((typeof e.errors) == 'string') {
            //single error
            //display the message
            alert(e.errors);
        } else {
            //array of errors
            //source: http://docs.kendoui.com/getting-started/using-kendo-with/aspnet-mvc/helpers/grid/faq#how-do-i-display-model-state-errors?
            var message = "The following errors have occurred:";
            //create a message containing all errors.
            $.each(e.errors, function (key, value) {
                if (value.errors) {
                    message += "\n";
                    message += value.errors.join("\n");
                }
            });
            //display the message
            alert(message);
        }
    } else if (e.errorThrown) {
        alert('Error happened');
    }
}

// CSRF (XSRF) security
function addAntiForgeryToken(data) {
    //if the object is undefined, create a new one.
    if (!data) {
        data = {};
    }
    //add token
    var tokenInput = $('input[name=__RequestVerificationToken]');
    if (tokenInput.length) {
        data.__RequestVerificationToken = tokenInput.val();
    }
    return data;
};


// Ajax activity indicator bound to ajax start/stop document events

$(document).ajaxStart(function () {
    StartPageLoading();
}).ajaxStop(function () {
    StopPageLoading();
});
function StartPageLoading(options) {
    if (options && options.animate) {
        $('.page-spinner-bar').remove();
        $('body').append('<div class="page-spinner-bar"><div class="bounce1"></div><div class="bounce2"></div><div class="bounce3"></div></div>');
    } else {
        $('.page-loading').remove();
        $('body').append('<div class="page-loading"><img src="' + wwwrootpath +'/administration/build/images/loading.gif"/>&nbsp;&nbsp;<span>' + (options && options.message ? options.message : 'Loading...') + '</span></div>');
    }
}

function StopPageLoading() {
    $('.page-loading, .page-spinner-bar').remove();
}
