
function getTodayDateStr() {
    var today = new Date();
    var y = today.getFullYear();
    var m = String(today.getMonth() + 1).padStart(2, '0');
    var d = String(today.getDate()).padStart(2, '0');
    return y + '-' + m + '-' + d;
}

// Example usage: Populate with sample data
$(document).ready(function () {

    // showDev('loaded')

    if (typeof setDate === 'function') {
        setDate('#billDate', getTodayDateStr());
    } else {
        $('#billDate').val(getTodayDateStr());
    }

    //#region Select 2

    const initializeSelect = () => {
        // $('.searchableSelect').select2({
        //     width: '100%',
        //     allowClear: true,
        //     placeholder: 'Select an option',
        //     language: { noResults: () => 'No results found' },
        //     escapeMarkup: markup => markup
        // });
    };

    initializeSelect();

    //#endregion

    //#region Populate TopTable (_CustomGrid)

    // Flatpickr for Date Filter
    if (typeof flatpickr !== "undefined") {
        // flatpickr("#dateFrom", {
        //     dateFormat: "d-m-Y",
        //     allowInput: true,
        //     onChange: function () {
        //         if (jobGrid) jobGrid.ajax.reload();
        //     }
        // });

        // flatpickr("#dateTo", {
        //     dateFormat: "d-m-Y",
        //     allowInput: true,
        //     onChange: function () {
        //         if (jobGrid) jobGrid.ajax.reload();
        //     }
        // });
    }

    var jobGrid = null;
    if ($.gctlGrid) {
        jobGrid = $.gctlGrid.initFromModel({
            gridId: 'JobSettingsTable',
            pageLength: 5,
            ajaxData: function (d) {
                d.customerName = $('#customerFilter').val();
                d.shipmentMode = $('#shipmentModeFilter').val();
                d.dateFrom = $('#dateFrom').val();
                d.dateTo = $('#dateTo').val();
            }
        });
    }

    // Reload grid on filter change
    $('#customerFilter, #shipmentModeFilter')
        .on('change', function () {
            if (jobGrid) {
                jobGrid.ajax.reload();
            }
        });

    $('#dateFrom, #dateTo').on('change keyup', function () {
        if (jobGrid) {
            jobGrid.ajax.reload();
        }
    });

    //#endregion

    //#region On click / radio select populate Form

    // Radio selection or row click in JobSettingsTable
    $(document).on('change', 'input[name="jobSelect"]', function () {
        const jobId = $(this).val();
        if (jobId) {
            PopulateTheForm(jobId);
        }
    });

    // Click on Job No link or View button to load details
    $(document).on('click', '.job-detail-link, .btn-view-job', function (e) {
        e.preventDefault();
        const jobId = $(this).data('id');
        if (jobId) {
            PopulateTheForm(jobId);
        }
    });

    // Customer change: load customer address and related delivery addresses
    $(document).on('change', '#customerId', function () {
        if (window._isPopulatingBillForm) {
            return;
        }
        var customerId = $(this).val();
        loadCustomerInfo(customerId);

        var shipmentModeId = $('#shipmentModeId').val();
        if (customerId && shipmentModeId) {
            populateChargeTblFunc($('#sdId').val() || 0, $('#billNo').val() || '', customerId, shipmentModeId);
        }
    });

    // Shipment Mode change: reload Custom Handling Charges when both Customer and Shipment Mode are selected
    $(document).on('change', '#shipmentModeId', function () {
        if (window._isPopulatingBillForm) {
            return;
        }
        var shipmentModeId = $(this).val();
        var customerId = $('#customerId').val();
        if (customerId && shipmentModeId) {
            populateChargeTblFunc($('#sdId').val() || 0, $('#billNo').val() || '', customerId, shipmentModeId);
        }
    });



    //#endregion

    //#region nicher table (_CustomGrid: BillHistoryTable)
    var billHistoryGrid = null;
    if ($.gctlGrid) {
        billHistoryGrid = $.gctlGrid.initFromModel({
            gridId: 'BillHistoryTable',
            pageLength: 10
        });
    }

    // Click on Bill No link in BillHistoryTable to populate the form
    $(document).on('click', '.bill-detail-link', function (e) {
        e.preventDefault();
        const billNo = $(this).data('id') || $(this).text().trim();
        if (!billNo) return;

        $.ajax({
            url: '/JobBillEntry/GetBillDetail',
            type: 'GET',
            data: { billNo: billNo },
            success: function (response) {
                if (response && response.success === false) {
                    toastr.warning(response.message || "Bill not found.");
                    return;
                }
                clearForm();
                populateForm(response);

                PopulateExpDetailsTable(response.id, billNo);
                populateChargeTblFunc(response.id, billNo);

                if (response.id) {
                    $('input[name="jobSelect"]').prop('checked', false);
                    $('input[name="jobSelect"][value="' + response.id + '"]').prop('checked', true);
                }

                toastr.info("Loaded Bill: " + billNo);
            },
            error: function () {
                toastr.error("Error loading bill details.");
            }
        });
    });

    // Delete selected bills using top toolbar delete button
    $('#deleteBillEntryBtn').on('click', function (e) {
        e.preventDefault();

        if (window.JobBillEntryPermissions && !window.JobBillEntryPermissions.canDelete) {
            if (typeof window.showNoAccessModal === 'function') {
                window.showNoAccessModal("You do not have permission to delete bills.", "Access Denied", 10);
            } else {
                toastr.error("You do not have permission to delete bills.");
            }
            return;
        }

        var selectedBills = [];
        $('#BillHistoryTable tbody input[type="checkbox"]:checked').each(function () {
            var val = $(this).val() || $(this).data('id');
            if (val) {
                selectedBills.push(String(val));
            }
        });

        if (selectedBills.length === 0) {
            toastr.warning("Please select at least one bill to delete.");
            return;
        }

        if (!confirm("Are you sure you want to delete the selected " + selectedBills.length + " bill(s)?")) {
            return;
        }

        $.ajax({
            url: '/JobBillEntry/DeleteBills',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(selectedBills),
            success: function (response) {
                if (response.success) {
                    toastr.success(response.message || "Selected bill(s) deleted successfully.");

                    var currentBillNo = $('#billNo').val();
                    if (currentBillNo && selectedBills.indexOf(currentBillNo) !== -1) {
                        clearForm();
                    }

                    if (billHistoryGrid) {
                        billHistoryGrid.ajax.reload();
                    }
                    if (jobGrid) {
                        jobGrid.ajax.reload();
                    }
                } else {
                    toastr.error(response.message || "Failed to delete bills.");
                }
            },
            error: function (xhr, status, error) {
                console.error(error);
                toastr.error("An error occurred while deleting bills.");
            }
        });
    });
    //#endregion

    function fetchNextBillNo(prefixId) {
        var pId = prefixId || $('#prifixId').val() || '0001';
        $.ajax({
            url: '/JobBillEntry/GetNextBillNo',
            type: 'GET',
            data: { prefixId: pId },
            success: function (res) {
                if (res && res.success && res.billNo) {
                    $('#billNo').val(res.billNo);
                }
            }
        });
    }

    $('#btnGetBillNo').on('click', function (e) {
        e.preventDefault();
        fetchNextBillNo($('#prifixId').val());
    });

    $(document).on('change', '#prifixId', function () {
        if (window._isPopulatingBillForm) return;
        var currentBillNo = $('#billNo').val();
        if (!currentBillNo || currentBillNo.indexOf('_') !== -1) {
            fetchNextBillNo($(this).val());
        }
    });

    //#region Submit
    $('#saveBillEntryBtn').on('click', function (e) {
        e.preventDefault();

        var billNoVal = $('#billNo').val();
        var isNewBill = !billNoVal;
        if (window.JobBillEntryPermissions) {
            if (isNewBill && !window.JobBillEntryPermissions.canAdd) {
                if (typeof window.showNoAccessModal === 'function') {
                    window.showNoAccessModal("You do not have permission to create/add bills.", "Access Denied", 10);
                } else {
                    toastr.error("You do not have permission to create/add bills.");
                }
                return;
            }
            if (!isNewBill && !window.JobBillEntryPermissions.canEdit) {
                if (typeof window.showNoAccessModal === 'function') {
                    window.showNoAccessModal("You do not have permission to update bills.", "Access Denied", 10);
                } else {
                    toastr.error("You do not have permission to update bills.");
                }
                return;
            }
        }

        var jobNo = $('#jobNo').val() || $('#jobNoHidden').val();
        if (!jobNo) {
            toastr.warning("Please select a job first.");
            return;
        }

        var chcItems = [];
        $('#chargeTableBody tr').each(function () {
            var $row = $(this);
            var isChecked = $row.find('.includeChk').is(':checked');
            if (isChecked) {
                var chcVal = $row.find('.chcBillAmtInput').length ? parseFloat($row.find('.chcBillAmtInput').val()) : parseFloat($row.data('billamt'));
                if (isNaN(chcVal)) chcVal = 0;
                var descVal = $row.find('.chcDescInput').length ? $row.find('.chcDescInput').val() : String($row.data('desc') || '');
                chcItems.push({
                    chcid: String($row.data('chcid') || ''),
                    billHead: String($row.data('billhead') || ''),
                    description: descVal,
                    billAmount: chcVal,
                    isReceiptable: String($row.data('isrec') || '')
                });
            }
        });

        var expenseItems = [];
        $('#expenceDetailTableBody tr').each(function () {
            var $row = $(this);
            var isChecked = $row.find('.includeExpenseChk').is(':checked');
            if (isChecked) {
                var expBillAmt = parseFloat($row.find('.expBillAmtInput').val());
                if (isNaN(expBillAmt)) expBillAmt = 0;
                var confAmt = parseFloat($row.data('confirmamt'));
                if (isNaN(confAmt)) confAmt = 0;

                expenseItems.push({
                    expenseHeadId: String($row.data('headid') || ''),
                    billHead: String($row.data('head') || ''),
                    confirmAmt: confAmt,
                    billAmt: expBillAmt
                });
            }
        });

        var assessableVal = parseFloat($('#invBdtTotal').val());
        if (isNaN(assessableVal) || assessableVal <= 0) {
            toastr.warning("Assessable Value is required.");
            $('#invBdtTotal').focus();
            return;
        }

        var requestData = {
            billNo: $('#billNo').val() || '',
            prifixId: $('#prifixId').val() || '0001',
            branchCode: $('#branchCode').val() || '',
            billDate: $('#billDate').val() || '',
            jobNo: jobNo,
            branchCode: $('#branchCode').val() || '',
            customerId: $('#customerId').val() || '',
            shipmentModeId: $('#shipmentModeId').val() || '',
            destinationId: $('#destinationId').val() || '',
            remarks: $('#remarks').val() || '',
            agComm: parseFloat($('#agComm').val()) || null,
            onInvVal: parseFloat($('#onInvVal').val()) || null,
            amount: parseFloat($('#amount').val()) || null,
            specialDiscount: parseFloat($('#disc').val()) || null,
            itc: parseFloat($('#itc').val()) || null,
            cv: parseFloat($('#cv').val()) || null,
            vatCurrAccCf: parseFloat($('#vatCurrAccCf').val()) || null,
            vatCurrAccTransport: parseFloat($('#vatCurrAccTransport').val()) || null,
            advanceAmount: parseFloat($('#advanceAmount').val()) || null,
            lcValue: parseFloat($('#lcValue').val()) || null,
            lcValCurrencyId: $('#lcValCurrencyId').val() || '',
            bdtRate: parseFloat($('#bdtRate').val()) || null,
            bdtTotal: parseFloat($('#bdtTotal').val()) || null,
            invoiceValue: parseFloat($('#invoiceValue').val()) || null,
            invValCurrencyId: $('#invValCurrencyId').val() || '',
            assessableRate: parseFloat($('#invBdtRate').val()) || null,
            assessableValue: assessableVal,
            advanceAmount: parseFloat($('#advanceAmount').val()) || null,
            itc: parseFloat($('#itc').val()) || null,
            cv: parseFloat($('#cv').val()) || null,
            vatCurrAccTransport: parseFloat($('#vatCurrAccTransport').val()) || null,
            vatCurrAccCf: parseFloat($('#vatCurrAccCf').val()) || null,
            chcItems: chcItems,
            expenseItems: expenseItems
        };

        var $btn = $(this);
        $btn.prop('disabled', true);

        $.ajax({
            url: '/JobBillEntry/SaveBill',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(requestData),
            success: function (response) {
                $btn.prop('disabled', false);
                if (response.success) {
                    toastr.success(response.message || "Bill saved successfully!");
                    clearForm();
                    $('input[name="jobSelect"]').prop('checked', false);
                    if (jobGrid) {
                        jobGrid.ajax.reload();
                    }
                    if (billHistoryGrid) {
                        billHistoryGrid.ajax.reload();
                    } else if (window.BillHistoryTable) {
                        window.BillHistoryTable.ajax.reload();
                    } else if ($.fn.DataTable && $.fn.DataTable.isDataTable('#BillHistoryTable')) {
                        $('#BillHistoryTable').DataTable().ajax.reload();
                    }
                } else {
                    toastr.error(response.message || "Failed to save bill.");
                }
            },
            error: function (xhr, status, error) {
                $btn.prop('disabled', false);
                console.error(error);
                toastr.error("An error occurred while saving the bill.");
            }
        });
    });

    function calculateTotalBillAmount() {
        var total = 0;

        // Sum included custom handling charges
        $('#chargeTableBody tr').each(function () {
            var $row = $(this);
            if ($row.find('.includeChk').is(':checked')) {
                var amt = $row.find('.chcBillAmtInput').length ? parseFloat($row.find('.chcBillAmtInput').val()) : parseFloat($row.data('billamt'));
                if (!isNaN(amt)) {
                    total += amt;
                }
            }
        });

        // Sum included expense details
        $('#expenceDetailTableBody tr').each(function () {
            var $row = $(this);
            if ($row.find('.includeExpenseChk').is(':checked')) {
                var amt = parseFloat($row.find('.expBillAmtInput').val());
                if (isNaN(amt)) {
                    amt = parseFloat($row.data('billamt')) || 0;
                }
                if (!isNaN(amt)) {
                    total += amt;
                }
            }
        });

        // Add Agency Commission Amount if populated
        var agComm = parseFloat($('#agComm').val());
        // If amount was not manually entered, update #amount with the calculated total
        $('#amount').val(total.toFixed(2));
    }

    $(document).on('change', '#chargeTableBody .includeChk', calculateTotalBillAmount);
    $(document).on('input change', '#chargeTableBody .chcBillAmtInput', calculateTotalBillAmount);
    $(document).on('change', '#expenceDetailTableBody .includeExpenseChk', calculateTotalBillAmount);
    $(document).on('input change', '#expenceDetailTableBody .expBillAmtInput', calculateTotalBillAmount);

    //#region Auto-calculations for LC and Invoice/Assessable
    var _isCalcInProgress = false;

    // LC Value, BDT Rate, LC Value (BDT Total)
    $(document).on('input change', '#lcValue, #bdtRate, #bdtTotal', function () {
        if (window._isPopulatingBillForm || _isCalcInProgress) return;
        _isCalcInProgress = true;
        try {
            var inputId = $(this).attr('id');
            var lcVal = parseFloat($('#lcValue').val());
            var bdtRate = parseFloat($('#bdtRate').val());
            var bdtTotal = parseFloat($('#bdtTotal').val());

            if (inputId === 'lcValue' || inputId === 'bdtRate') {
                if (!isNaN(lcVal) && !isNaN(bdtRate)) {
                    $('#bdtTotal').val((lcVal * bdtRate).toFixed(2));
                } else if (inputId === 'lcValue' && !isNaN(lcVal) && lcVal > 0 && !isNaN(bdtTotal)) {
                    $('#bdtRate').val((bdtTotal / lcVal).toFixed(4));
                }
            } else if (inputId === 'bdtTotal') {
                if (!isNaN(bdtTotal) && !isNaN(lcVal) && lcVal > 0) {
                    $('#bdtRate').val((bdtTotal / lcVal).toFixed(4));
                } else if (!isNaN(bdtTotal) && !isNaN(bdtRate) && bdtRate > 0) {
                    $('#lcValue').val((bdtTotal / bdtRate).toFixed(2));
                }
            }
        } finally {
            _isCalcInProgress = false;
        }
    });

    // Invoice Value / Rate, Assessable Rate, Assessable Value (BDT)
    $(document).on('input change', '#invoiceValue, #invBdtRate, #invBdtTotal', function () {
        if (window._isPopulatingBillForm || _isCalcInProgress) return;
        _isCalcInProgress = true;
        try {
            var inputId = $(this).attr('id');
            var invVal = parseFloat($('#invoiceValue').val());
            var assessRate = parseFloat($('#invBdtRate').val());
            var assessVal = parseFloat($('#invBdtTotal').val());

            if (inputId === 'invoiceValue' || inputId === 'invBdtRate') {
                if (!isNaN(invVal) && !isNaN(assessRate)) {
                    $('#invBdtTotal').val((invVal * assessRate).toFixed(2));
                } else if (inputId === 'invoiceValue' && !isNaN(invVal) && invVal > 0 && !isNaN(assessVal)) {
                    $('#invBdtRate').val((assessVal / invVal).toFixed(4));
                }
            } else if (inputId === 'invBdtTotal') {
                if (!isNaN(assessVal) && !isNaN(invVal) && invVal > 0) {
                    $('#invBdtRate').val((assessVal / invVal).toFixed(4));
                } else if (!isNaN(assessVal) && !isNaN(assessRate) && assessRate > 0) {
                    $('#invoiceValue').val((assessVal / assessRate).toFixed(2));
                }
            }
        } finally {
            _isCalcInProgress = false;
        }
    });
    //#endregion
    //#endregion

    //#region SampleData

    var sampleData = {
        shipmentModeId: '1', // Assuming '1' is a valid option value
        isCustomJobNo: true,
        jobNo: 'JOB12345',
        jobDate: '2023-10-01',
        customerId: '2',
        customerDeliveryAddress: '123 Main St, City, Country',
        portId: '3',
        docsReceivedDate: '2023-09-15',
        lcExpNo: 'LC123456',
        lcValue: '100000',
        ipEpNo: 'IP789',
        ipDate: '2023-09-20',
        importerId: '4',
        invoiceNo: 'INV001',
        invoiceDate: '2023-09-25',
        blNo: 'BL987654',
        blDate: '2023-10-05',
        beNo: 'BE111222',
        beDate: '2023-10-10',
        containerNo: 'CONT123',
        containerSize: '20FT',
        lcaNo: 'LCA456',
        dischargeDate: '2023-10-15',
        materialDescription: 'Sample materials for import',
        quantity: 100,
        quantityUnitId: '5', // Assuming '5' is PKG unit
        weight: 5000,
        weightUnitId: '6', // Assuming '6' is KG unit
        forwarderId: '7',
        vesselRottNo: 'VESSEL001',
        remarks: 'Sample remarks'
    };

    //populateForm(sampleData);

    //#endregion

    //#region btnAdd Head

    $("#btnAddCost").click(function (e) {
        e.preventDefault();
        if (window.JobBillEntryPermissions && !window.JobBillEntryPermissions.canAdd && !window.JobBillEntryPermissions.canEdit) {
            if (typeof window.showNoAccessModal === 'function') {
                window.showNoAccessModal("You do not have permission to add charges.", "Access Denied", 10);
            } else {
                toastr.error("You do not have permission to add charges.");
            }
            return;
        }
        AddCostHead();
    });

    //#endregion

    $("#btnClear").click(function () {
        clearForm();
    });

    $(document).on("click", ".deleteChrgBtn", function () {
        if (window.JobBillEntryPermissions && !window.JobBillEntryPermissions.canDelete) {
            if (typeof window.showNoAccessModal === 'function') {
                window.showNoAccessModal("You do not have permission to delete charges.", "Access Denied", 10);
            } else {
                toastr.error("You do not have permission to delete charges.");
            }
            return;
        }
        var tc = $(this).data("tc");
        DeleteCharge(tc);


    });


});

async function loadCustomerInfo(customerId, selectedDeliveryLocation) {
    if (!customerId) {
        $('#customerAddress').val('');
        if (typeof setSelect === 'function') {
            setSelect('#customerDeliveryAddress', '', true, [], false, 'Select Customer Delivery Address');
        } else {
            $('#customerDeliveryAddress').empty().append('<option value="">Select Customer Delivery Address</option>').val('').prop('disabled', true).trigger('change');
        }
        return;
    }

    try {
        var response = await $.ajax({
            url: '/JobBillEntry/CustomerInfo',
            type: 'GET',
            data: { customerId: customerId }
        });

        if (response && response.success && response.data) {
            var customer = response.data;
            $('#customerAddress').val(customer.customerAddress || '');

            var deliveryItems = (customer.delivaryAddress || []).map(function (d) {
                return {
                    id: d.delivaryId,
                    text: d.delivaryAddress
                };
            });

            var targetLocation = selectedDeliveryLocation;
            if (!targetLocation && deliveryItems.length > 0) {
                targetLocation = deliveryItems[0].id;
            }

            if (typeof setSelect === 'function') {
                setSelect(
                    '#customerDeliveryAddress',
                    targetLocation || '',
                    true,
                    deliveryItems,
                    false,
                    'Select Customer Delivery Address'
                );
            } else {
                var $delSelect = $('#customerDeliveryAddress').empty().append('<option value="">Select Customer Delivery Address</option>');
                deliveryItems.forEach(function (item) {
                    $delSelect.append($('<option></option>').val(item.id).text(item.text));
                });
                $delSelect.val(targetLocation || '').prop('disabled', true).trigger('change');
            }
        }
    } catch (e) {
        console.error('Error loading customer info:', e);
    }
}


//#region delete head

function DeleteCharge(tc) {
    $.ajax({
        url: '/JobBillEntry/DeleteCharge',   // adjust to your controller/action
        type: 'POST',
        data: { tc: tc },
        success: function (response) {
            if (response.success) {
                toastr.success("Deleted successfully!");
                // Optionally refresh table here
                var tc = $('#sdId').val();

                populateChargeTblFunc(tc, $('#billNo').val());

            } else {
                toastr.error("Delete failed: " + (response.error || ""));
            }
        },
        error: function (xhr, status, error) {
            alert("Error: " + error);
        }
    });
}

//#endregion



//#region add cost head

function AddCostHead() {
    // Collect values from form
    var headId = $("#headId").val();
    var cost = $("#cost").val();
    var jobNo = $("#jobNo").val();
    var customerId = $("#customerId").val();
    var tc = $('#sdId').val();
    var expenseTypeId = $('#shipmentModeId').val() || '';

    // Send to controller via AJAX
    $.ajax({
        url: '/JobBillEntry/AddCost',   // <-- adjust controller/action name
        type: 'POST',
        data: {
            headId: headId,
            cost: cost,
            jobNo: jobNo,
            customerId: customerId,
            tc: tc,
            expenseTypeId: expenseTypeId
        },
        success: function (response) {
            // showDev(response)
            if (response.success) {
                toastr.success("Cost added successfully!");
                // Optionally refresh table or clear inputs

                populateChargeTblFunc(response.sepTC, $('#billNo').val(), customerId, expenseTypeId);
                //callHelp(response.sepTC)
            } else {
                toastr.error("Failed to add cost: " + (response.error || ""));
            }
        },
        error: function (xhr, status, error) {
            alert("Error: " + error);
        }
    });
}

function callHelp(jobId) {
    // showDev(jobId);

}

//#endregion


//#region Clr

function clearForm() {
    // Text inputs
    $('#sdId').val('');

    $('#jobNo').val('');
    $('#jobNoHidden').val('');
    $('#customerDeliveryAddress').val('');
    $('#lcExpNo').val('');
    $('#lcValue').val('');
    $('#ipEpNo').val('');
    $('#invoiceNo').val('');
    $('#blNo').val('');
    $('#beNo').val('');
    $('#containerNo').val('');
    $('#containerSize').val('');
    $('#lcaNo').val('');
    $('#materialDescription').val('');
    $('#quantity').val('');
    $('#weight').val('');
    $('#vesselRottNo').val('');
    $('#remarks').val('');
    $('#creationDate').text('');
    $('#lastUpdateDate').text('');
    $('#billNo').val('');
    $('#prifixId').val('0001').trigger('change');
    $('#branchCode').val('').trigger('change');
    $('#poNo').val('');
    $('#advanceAmount').val('');
    $('#itc').val('');
    $('#cv').val('');
    $('#vatCurrAccTransport').val('');
    $('#vatCurrAccCf').val('');
    $('#customerAddress').val('');
    $('#lcNo').val('');
    $('#bdtRate').val('');
    $('#bdtTotal').val('');
    $('#invoiceValue').val('');
    $('#invBdtRate').val('');
    $('#invBdtTotal').val('');
    $('#noTransport').val('');
    $('#demarageDay').val('');
    $('#undertakingNo').val('');
    $('#efrNo').val('');
    $('#rotNo').val('');
    $('#hawb').val('');
    $('#packQty').val('');
    $('#forwarderId').val('');
    $('#consoleNo').val('');
    $('#agComm').val('');
    $('#onInvVal').val('');
    $('#amount').val('');
    $('#cost').val('');
    $('#disc').val('');
    $('#branchCode').val('');
    $('#branchName').val('');
    $('#itc').val('');
    $('#cv').val('');
    $('#vatCurrAccCf').val('');
    $('#vatCurrAccTransport').val('');
    $('#advanceAmount').val('');
    $('#lcValCurrencyId').val('').trigger('change');
    $('#invValCurrencyId').val('').trigger('change');

    // Date fields (using setDate)
    if (typeof setDate === 'function') {
        setDate('#billDate', getTodayDateStr(), false);
        setDate('#jobDate', '', true);
        setDate('#docsReceivedDate', '', true);
        setDate('#expDate', '', true);
        setDate('#lcDate', '', true);
        setDate('#invoiceDate', '', true);
        setDate('#ipDate', '', true);
        setDate('#arrivalDate', '', true);
        setDate('#blDate', '', true);
        setDate('#beDate', '', true);
        setDate('#efrDate', '', true);
        setDate('#etaDeliveryDate', '', true);
        setDate('#actualDeliveryDate', '', true);
        setDate('#unstuffingDate', '', true);
        setDate('#etdDate', '', true);
        setDate('#etaDate', '', true);
        setDate('#ataDate', '', true);
        setDate('#etbDate', '', true);
        setDate('#atbDate', '', true);
        setDate('#dateOfClearence', '', true);
    } else {
        $('#billDate, #jobDate, #docsReceivedDate, #expDate, #lcDate, #invoiceDate, #ipDate, #arrivalDate, #blDate, #beDate, #efrDate, #etaDeliveryDate, #actualDeliveryDate, #unstuffingDate, #etdDate, #etaDate, #ataDate, #etbDate, #atbDate, #dateOfClearence').val('');
    }

    // Dropdowns
    $('#shipmentModeId, #customerId, #customerDeliveryAddress, #portId, #importerId, #quantityUnitId, #weightUnitId, #packQtyUnitId, #forwarderId, #placeOfLoadingId, #shedYardId, #freightChargeId, #lcValCurrencyId, #invValCurrencyId, #destinationId, #headId').val('').trigger('change');
    if (window.initCustomDropdowns) {
        window.initCustomDropdowns(document, true);
    }

    // Textarea
    $('#shipmentStatus').val('');
    $('#autoId').val('');

    // Checkboxes
    $('#isCustomJobNo').prop('checked', false);

    var tbody1 = $("#chargeTableBody");
    tbody1.empty(); // clear old rows

    var tbody2 = $("#expenceDetailTableBody");
    tbody2.empty(); // clear old rows

}

//#endregion

//#region Function to populate the form with data
function populateBottomForm(data) {

    // showDev(data);

    // Date fields
    if (typeof setDate === 'function') {
        if (data.etaDeliveryDate) setDate('#etaDeliveryDate', data.etaDeliveryDate);
        if (data.actualDeliveryDate) setDate('#actualDeliveryDate', data.actualDeliveryDate);
        if (data.unstuffingDate) setDate('#unstuffingDate', data.unstuffingDate);
        if (data.etdDate) setDate('#etdDate', data.etdDate);
    } else {
        if (data.etaDeliveryDate) $('#etaDeliveryDate').val(data.etaDeliveryDate.split('T')[0]);
        if (data.actualDeliveryDate) $('#actualDeliveryDate').val(data.actualDeliveryDate.split('T')[0]);
        if (data.unstuffingDate) $('#unstuffingDate').val(data.unstuffingDate.split('T')[0]);
        if (data.etdDate) $('#etdDate').val(data.etdDate.split('T')[0]);
    }

    // Dropdowns
    if (data.placeOfLoadingID) {
        $('#placeOfLoadingId').val(data.placeOfLoadingID).trigger('change');
    }
    if (data.shedYardID) {
        $('#shedYardId').val(data.shedYardID).trigger('change');
    }
    if (data.freightChargeID) {
        $('#freightChargeId').val(data.freightChargeID).trigger('change');
    }

    // Textarea
    if (data.shipmentStatus) {
        $('#shipmentStatus').val(data.shipmentStatus);
    }

    if (data.autoId) {
        $('#autoId').val(data.autoId);
    }
}


function populateForm(data) {
    window._isPopulatingBillForm = true;
    try {
        console.log(data);

    // showDev(data);

    $('#sdId').val(data.id || '');

    // Text & Numeric inputs
    $('#billNo').val(data.billNo || '').prop('readonly', true);
    $('#prifixId').val(data.prifixId || '0001').trigger('change');
    $('#branchCode').val(data.branchCode || '').trigger('change');
    $('#poNo').val(data.poNo || '');
    $('#advanceAmount').val(data.advanceAmount != null ? data.advanceAmount : '');
    $('#itc').val(data.itc != null ? data.itc : '');
    $('#cv').val(data.cv != null ? data.cv : '');
    $('#vatCurrAccTransport').val(data.vatCurrAccTransport != null ? data.vatCurrAccTransport : '');
    $('#vatCurrAccCf').val(data.vatCurrAccCf != null ? data.vatCurrAccCf : '');
    $('#customerAddress').val(data.customerAddress || '');
    $('#lcNo').val(data.lcNo || '');
    $('#lcValCurrencyId').val(data.lcValCurrencyId || '').trigger('change');
    $('#bdtRate').val(data.bdtRate != null ? data.bdtRate : '');
    $('#bdtTotal').val(data.bdtTotal != null ? data.bdtTotal : '');
    $('#invoiceValue').val(data.invoiceValue != null ? data.invoiceValue : '');
    $('#invValCurrencyId').val(data.invValCurrencyId || '').trigger('change');
    $('#invBdtRate').val(data.invBdtRate != null ? data.invBdtRate : '');
    $('#invBdtTotal').val(data.invBdtTotal != null ? data.invBdtTotal : '');
    $('#noTransport').val(data.noTransport != null ? data.noTransport : '');
    $('#demarageDay').val(data.demarageDay != null ? data.demarageDay : '');
    $('#undertakingNo').val(data.undertakingNo || '');
    $('#efrNo').val(data.efrNo || '');
    $('#rotNo').val(data.rotNo || '');
    $('#hawb').val(data.hawb || '');
    $('#packQty').val(data.packQty != null ? data.packQty : '');
    $('#consoleNo').val(data.consoleNo || '');
    $('#destinationId').val(data.destinationId || '').trigger('change');
    $('#agComm').val(data.agComm != null ? data.agComm : '');
    $('#onInvVal').val(data.onInvVal != null ? data.onInvVal : '');
    $('#amount').val(data.amount != null ? data.amount : '');
    $('#disc').val(data.specialDiscount != null ? data.specialDiscount : '');
    $('#branchCode').val(data.branchCode || '');
    $('#branchName').val(data.branchName || data.branchCode || '');
    $('#itc').val(data.itc != null ? data.itc : '');
    $('#cv').val(data.cv != null ? data.cv : '');
    $('#vatCurrAccCf').val(data.vatCurrAccCf != null ? data.vatCurrAccCf : '');
    $('#vatCurrAccTransport').val(data.vatCurrAccTransport != null ? data.vatCurrAccTransport : '');
    $('#advanceAmount').val(data.advanceAmount != null ? data.advanceAmount : '');
    $('#headId').val(data.headId || '').trigger('change');

    // Dates using setDate
    var targetBillDate = data.billDate || getTodayDateStr();
    if (typeof setDate === 'function') {
        setDate('#billDate', targetBillDate, false);
        setDate('#jobDate', data.jobDate || '', true);
        setDate('#docsReceivedDate', data.docsReceivedDate || data.docReceivedDate || '', true);
        setDate('#expDate', data.expDate || '', true);
        setDate('#lcDate', data.lcDate || '', true);
        setDate('#invoiceDate', data.invoiceDate || '', true);
        setDate('#ipDate', data.ipDate || '', true);
        setDate('#arrivalDate', data.arrivalDate || '', true);
        setDate('#blDate', data.blDate || '', true);
        setDate('#beDate', data.beDate || '', true);
        setDate('#efrDate', data.efrDate || '', true);
        setDate('#dischargeDate', data.dischargeDate || '', true);
        setDate('#etaDeliveryDate', data.etaDeliveryDate || '', true);
        setDate('#actualDeliveryDate', data.actualDeliveryDate || '', true);
        setDate('#unstuffingDate', data.unstuffingDate || '', true);
        setDate('#etdDate', data.etdDate || '', true);
        setDate('#etaDate', data.etaDate || '', true);
        setDate('#ataDate', data.ataDate || '', true);
        setDate('#etbDate', data.etbDate || '', true);
        setDate('#atbDate', data.atbDate || '', true);
        setDate('#dateOfClearence', data.dateOfClearence || '', true);
    } else {
        $('#billDate').val(targetBillDate);
        $('#jobDate').val(data.jobDate || '');
        $('#docsReceivedDate').val(data.docsReceivedDate || data.docReceivedDate || '');
        $('#expDate').val(data.expDate || '');
        $('#lcDate').val(data.lcDate || '');
        $('#invoiceDate').val(data.invoiceDate || '');
        $('#ipDate').val(data.ipDate || '');
        $('#arrivalDate').val(data.arrivalDate || '');
        $('#blDate').val(data.blDate || '');
        $('#beDate').val(data.beDate || '');
        $('#efrDate').val(data.efrDate || '');
        $('#dischargeDate').val(data.dischargeDate || '');
        $('#etaDeliveryDate').val(data.etaDeliveryDate || '');
        $('#actualDeliveryDate').val(data.actualDeliveryDate || '');
        $('#unstuffingDate').val(data.unstuffingDate || '');
        $('#etdDate').val(data.etdDate || '');
        $('#etaDate').val(data.etaDate || '');
        $('#ataDate').val(data.ataDate || '');
        $('#etbDate').val(data.etbDate || '');
        $('#atbDate').val(data.atbDate || '');
        $('#dateOfClearence').val(data.dateOfClearence || '');
    }

    window._isPopulatingBillForm = true;
    $('#shipmentModeId').val(data.shipmentModeId || '').trigger('change');
    $('#isCustomJobNo').prop('checked', data.isCustomJobNo || false);
    $('#jobNo').val(data.jobNo || '');
    $('#jobNoHidden').val(data.jobNo || '');
    $('#customerId').val(data.customerId || '').trigger('change');
    if (data.customerId) {
        loadCustomerInfo(data.customerId, data.customerDeliveryAddress);
    } else {
        $('#customerDeliveryAddress').val(data.customerDeliveryAddress || '').trigger('change');
    }
    $('#portId').val(data.portId || '').trigger('change');
    $('#lcExpNo').val(data.lcExpNo || '');
    $('#lcValue').val(data.lcValue != null ? data.lcValue : '');
    $('#ipEpNo').val(data.ipEpNo || '');
    $('#importerId').val(data.importerId || '').trigger('change');
    $('#invoiceNo').val(data.invoiceNo || '');
    $('#blNo').val(data.blNo || '');
    $('#beNo').val(data.beNo || '');
    $('#containerNo').val(data.containerNo || '');
    $('#containerSize').val(data.containerSize || '');
    $('#lcaNo').val(data.lcaNo || '');
    $('#materialDescription').val(data.materialDescription || '');
    $('#quantity').val(data.quantity != null ? data.quantity : '');
    $('#quantityUnitId').val(data.quantityUnitId || '').trigger('change');
    $('#weight').val(data.weight != null ? data.weight : '');
    $('#weightUnitId').val(data.weightUnitId || '').trigger('change');
    $('#packQtyUnitId').val(data.packQtyUnitId || '').trigger('change');
    $('#placeOfLoadingId').val(data.placeOfLoadingId || '').trigger('change');
    $('#shedYardId').val(data.shedYardId || '').trigger('change');
    $('#freightChargeId').val(data.freightChargeId || '').trigger('change');
    $('#forwarderId').val(data.forwarderId || '').trigger('change');
    $('#vesselRottNo').val(data.vesselRottNo || '');
    $('#remarks').val(data.remarks || '');
    $('#creationDate').text(data.createdAt ? String(data.createdAt).split('T')[0] : '');
    $('#lastUpdateDate').text(data.updatedAt ? String(data.updatedAt).split('T')[0] : '');

    // Ensure computed totals are filled if missing
    var curLcVal = parseFloat($('#lcValue').val());
    var curBdtRate = parseFloat($('#bdtRate').val());
    if (!isNaN(curLcVal) && !isNaN(curBdtRate) && !$('#bdtTotal').val()) {
        $('#bdtTotal').val((curLcVal * curBdtRate).toFixed(2));
    }

    var curInvVal = parseFloat($('#invoiceValue').val());
    var curAssessRate = parseFloat($('#invBdtRate').val());
    if (!isNaN(curInvVal) && !isNaN(curAssessRate) && !$('#invBdtTotal').val()) {
        $('#invBdtTotal').val((curInvVal * curAssessRate).toFixed(2));
    }

    if (window.initCustomDropdowns) {
        window.initCustomDropdowns(document, true);
    }
    } finally {
        window._isPopulatingBillForm = false;
    }
}

//#endregion

//#region Popultae helper table


// Example JSON data
var jsonChargeData = [
    { slNo: 1, isRec: "Yes", chc: "Head A", description: "Service Charge", billAmt: 500, include: true },
    { slNo: 2, isRec: "No", chc: "Head B", description: "Maintenance", billAmt: 300, include: false },
    { slNo: 3, isRec: "Yes", chc: "Head C", description: "Transport", billAmt: 200, include: true }
];

function populateChargeTable(data) {
    var tbody = $("#chargeTableBody");
    tbody.empty(); // clear old rows

    $.each(data, function (index, item) {
        var isIncluded = (item.include === true);
        var row = `
                <tr data-tc="${item.tc || ''}" data-chcid="${item.chcid || ''}" data-billhead="${item.chc || ''}" data-desc="${item.description || ''}" data-billamt="${item.billAmt != null ? item.billAmt : 0}" data-isrec="${item.isRec || ''}">
                    <td class="text-center">${item.serialNo || (index + 1)}</td>
                    <td class="text-center">${item.isRec || ''}</td>
                    <td class="text-start ps-2">${item.chc || ''}</td>
                    <td class="text-start ps-2">
                        <input type="text" class="form-control form-control-sm chcDescInput" value="${item.description || ''}" />
                    </td>
                    <td class="text-end pe-2">
                        <input type="number" step="0.01" class="form-control form-control-sm text-end chcBillAmtInput" value="${item.billAmt != null ? item.billAmt : 0}" />
                    </td>
                    <td class="text-center">
                        <input type="checkbox" class="form-check-input m-0 shadow-none includeChk" ${isIncluded ? "checked" : ""}>
                    </td>
                    <td class="text-center">
                        <button class="btn btn-sm btn-outline-danger border-0 deleteChrgBtn" data-tc="${item.tc}" title="Delete">
                            <i class="bi bi-trash3-fill"></i>
                        </button>
                    </td>
                </tr>
            `;
        tbody.append(row);
    });
}

// Populate table
function populateExpenseTable(data) {
    var tbody = $("#expenceDetailTableBody");
    tbody.empty(); // clear old rows

    $.each(data, function (i, item) {
        var isIncluded = (item.include === true);
        var row = `
                <tr data-headid="${item.expenseHeadId || ''}" data-head="${item.head || ''}" data-confirmamt="${item.confirmAmt || 0}" data-billamt="${item.billAmt || 0}">
                    <td class="text-center">${item.serialNo || (i + 1)}</td>
                    <td class="text-start ps-2">${item.head || ''}</td>
                    <td class="text-center">${item.isRec || ''}</td>
                    <td class="text-center">${item.serviceType || ''}</td>
                    <td class="text-end pe-2">${item.confirmAmt || 0}</td>
                    <td class="text-end pe-2">
                        <input type="number" class="form-control form-control-sm text-end expBillAmtInput"
                               value="${item.billAmt || 0}" />
                    </td>
                    <td class="text-center">
                        <input type="checkbox" class="form-check-input m-0 shadow-none includeExpenseChk" ${isIncluded ? "checked" : ""} />
                    </td>
                </tr>
            `;
        tbody.append(row);
    });
}


//#endregion


//#region popilate tables

function populateChargeTblFunc(jobId, billNo, customerId, shipmentModeId) {
    var jId = jobId !== undefined && jobId !== null ? jobId : ($('#sdId').val() || 0);
    var bNo = billNo !== undefined && billNo !== null ? billNo : ($('#billNo').val() || '');
    var cId = customerId !== undefined && customerId !== null ? customerId : ($('#customerId').val() || '');
    var sId = shipmentModeId !== undefined && shipmentModeId !== null ? shipmentModeId : ($('#shipmentModeId').val() || '');

    $.ajax({
        url: '/JobBillEntry/GetChrgTblData',
        type: 'GET',
        data: {
            id: jId,
            billNo: bNo,
            customerId: cId,
            shipmentModeId: sId
        },
        success: function (data) {
            // showDev(data, 'chrg tbl');
            if (data.success) {
                populateChargeTable(data.data);
            }
        },
        error: function () {
            toastr.error('Error loading charge details');
        }
    });
}

function PopulateExpDetailsTable(jobId, billNo) {
    $.ajax({
        url: '/JobBillEntry/GetExpDetailTbl',
        type: 'GET',
        data: { id: jobId, billNo: billNo || '' },
        success: function (data) {
            if (data.success) {
                populateExpenseTable(data.data);
            }
        },
        error: function () {
            toastr.error('Error loading expense details');
        }
    });
}
function PopulateTheForm(jobId) {
    $.ajax({
        url: '/JobBillEntry/GetJobDetail',
        type: 'GET',
        data: { id: jobId },
        success: function (data) {
            clearForm();
            populateForm(data);
            if (data.billNo) {
                $('#billNo').val(data.billNo);
            } else {
                $.ajax({
                    url: '/JobBillEntry/GetNextBillNo',
                    type: 'GET',
                    data: { prefixId: data.prifixId || '0001' },
                    success: function (res) {
                        if (res && res.success && res.billNo) {
                            $('#billNo').val(res.billNo);
                        }
                    }
                });
            }

            PopulateExpDetailsTable(jobId, data.billNo || '');
            populateChargeTblFunc(jobId, data.billNo || '');
        },
        error: function () {
            toastr.error('Error loading job details');
        }
    });
}

                    //#endregion