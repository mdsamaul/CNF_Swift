//#region Renderers
// window.gctlRenderers.ofrLink = function (data, type, row) {
//     return `<span class="ofr-no-link" style="cursor:pointer; text-decoration:underline;">${data ?? ''}</span>`;
// };
// formatDate assumed already registered globally (used elsewhere, e.g. Job Entry grid)
//#endregion

//#region Grid Init
let requisitionTable = null;

function LoadRequisitionList() {
    if (requisitionTable) {
        requisitionTable.ajax.reload();
        return;
    }
    requisitionTable = $.gctlGrid.initFromModel({ gridId: 'FundTable' });
}
//#endregion

//#region Delete Single & Multi
let pendingOfrNos = [];

$(document).on('click', '#operationfund-delete-modal .btn-close, #operationfund-delete-modal [data-bs-dismiss="modal"], #operationfund-delete-modal [data-dismiss="modal"]', function () {
    pendingOfrNos = [];
    const modalEl = document.getElementById('operationfund-delete-modal');
    if (modalEl) {
        if (window.bootstrap && bootstrap.Modal) {
            const modal = bootstrap.Modal.getInstance(modalEl);
            if (modal) modal.hide();
        }
        if (window.$) {
            $('#operationfund-delete-modal').modal('hide');
        }
    }
});

$('#Req-DeleteBtn').on('click', function () {
    let ofrNos = $('#FundTable input.form-check-input:checked')
        .map(function () { return $(this).val(); }).get();

    if (ofrNos.length === 0) {
        toastr.warning('Please select at least one record');
        return;
    }

    pendingOfrNos = ofrNos;
    const modalEl = document.getElementById('operationfund-delete-modal');
    if (modalEl) {
        const descEl = modalEl.querySelector('.title');
        if (descEl) {
            descEl.textContent = `Are you sure you want to delete the selected ${ofrNos.length} requisition(s)? This process cannot be undone.`;
        }
        if (window.bootstrap && bootstrap.Modal) {
            const modal = bootstrap.Modal.getOrCreateInstance(modalEl);
            modal.show();
        } else if (window.$) {
            $('#operationfund-delete-modal').modal('show');
        }
    }
});

$(document).on('click', '.js-operationfund-delete', function () {
    if (!pendingOfrNos || pendingOfrNos.length === 0) return;

    const ofrNos = pendingOfrNos;
    pendingOfrNos = [];

    const modalEl = document.getElementById('operationfund-delete-modal');
    if (modalEl) {
        if (window.bootstrap && bootstrap.Modal) {
            const modal = bootstrap.Modal.getInstance(modalEl);
            if (modal) modal.hide();
        } else if (window.$) {
            $('#operationfund-delete-modal').modal('hide');
        }
    }

    $.ajax({
        url: '/OperationFund/DeleteRequisition',
        type: 'POST',
        data: JSON.stringify(ofrNos),
        contentType: 'application/json',
        success: function (res) {
            if (res && res.success === false) {
                toastr.warning(res.message || 'Cannot delete.');
                return;
            }
            toastr.success((res && res.message) ? res.message : 'Deleted successfully');
            requisitionTable.ajax.reload();
            loadJobEntryList();
            ClearAfterClikButton();
            ClearTmpDetail();
        },
        error: function (xhr) {
            let msg = 'Delete Failed!';
            if (xhr.responseJSON && xhr.responseJSON.message) {
                msg = xhr.responseJSON.message;
            } else if (xhr.responseText) {
                try {
                    let parsed = JSON.parse(xhr.responseText);
                    msg = parsed.message || msg;
                } catch { }
            }
            toastr.error(msg);
        }
    });
});
//#endregion

//#region Requisition Details (unchanged)
function SetRequisitionDate(dateStr) {
    if (reqDatePicker) {
        let jsDate = dateStr ? new Date(dateStr) : new Date();
        reqDatePicker.setDate(jsDate, true, "d-m-Y");
    }
}

function copyToTmp(offrNo) {
    return $.ajax({
        url: '/OperationFund/CopyToTmp',
        type: 'POST',
        contentType: 'application/json',
        data: JSON.stringify(offrNo)
    });
}

function LoadRequisitionDetails(offrNo) {
    $.ajax({
        url: '/OperationFund/GetRequisitionDetails',
        type: 'GET',
        data: { offrNo: offrNo },
        success: function (res) {
            console.log(res);
            if (!res) {
                toastr.warning('No data found');
                return;
            }
            $('#Job-JoBNO').val(res.jobNo ?? '');
            $('#Job-ShipmentModeInput').val(res.shipmentMode ?? '');
            $('#Job-CustomerName').val(res.customerName ?? '');
            $('#Job-LCValue').val(res.lcValue ?? '');
            $('#Job-InvoiceNo').val(res.invoiceNo ?? '');
            $('#Job-InvoiceValue').val(res.invoiceValue ?? '');
            $('#Job-RequisitionNo').val(res.reqNo ?? '');
            $('#CustomerID').val(res.customerID ?? '');
            $('#ShipmentModeID').val(res.shipmentModeID ?? '');
            SetRequisitionDate(res.reqDate);
            // if (currencyChoice) currencyChoice.setChoiceByValue(res.currencyID);
            $('#Job-HAWB').val(res.hawb ?? '');
            $('#Job-MatDescription').val(res.materialDescription ?? '');
            $('#Job-Qty').val(res.qty ?? '');
            $('#Job-Weight').val(res.weight ?? '');
            setCurrencyValue('#Job-Currencies', res.currencyID ?? '', true);
            if (typeof loadAccountHeads === 'function') {
                loadAccountHeads($('#ServiceType'));
            }
        },
        error: function () {
            toastr.error('Failed to load requisition details!');
        }
    });
}
//#endregion

//#region Ready
$(document).ready(function () {
    LoadRequisitionList();

    $(document).on('click', '.ofr-no-link', function () {
        let ofrNo = $(this).text().trim();
        copyToTmp(ofrNo).done(function () {
            LoadRequisitionDetails(ofrNo);
            loadTmpDetails();
        }).fail(function () {
            toastr.error('Failed to load Expenses in Details!');
        });
    });
});
//#endregion