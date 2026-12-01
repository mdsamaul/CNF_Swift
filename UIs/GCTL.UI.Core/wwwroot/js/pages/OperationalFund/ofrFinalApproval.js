window.OfrFinalApproval = (function () {
    let initialized = false;
    let pendingTable = null;
    let historyTable = null;

    function C() { return window.OfrApprovalCommon; }

    function initPendingTable() {
        pendingTable = $('#fa-pending-table').DataTable({
            processing: true,
            serverSide: true,
            pageLength: 5,
            lengthMenu: [5, 10, 25, 50],
            order: [[4, 'desc']],
            ajax: {
                url: '/OFRApproval/GetFinalApprovalPending',
                type: 'POST',
                data: function (d) {
                    return {
                        draw: d.draw,
                        pageNumber: Math.floor(d.start / d.length) + 1,
                        pageSize: d.length,
                        searchTerm: d.search.value,
                        sortColumn: d.columns[d.order[0].column].data,
                        sortOrder: d.order[0].dir,
                        customerId: $('#fa-customer').val() || '',
                        shipmentModeId: $('#fa-shipmentMode').val() || '',
                        branch: $('#fa-branch').val() || '',
                        port: $('#fa-port').val() || '',
                        dateFrom: $('#fa-dateFrom').val() || '',
                        dateTo: $('#fa-dateTo').val() || ''
                    };
                }
            },
            columns: [
                {
                    data: 'ofrNo',
                    orderable: false,
                    className: 'text-center',
                    render: function (data) {
                        return `<input type="radio" class="form-check-input fa-select-radio" name="faSelect" value="${C().esc(data)}" aria-label="Select ${C().esc(data)}" />`;
                    }
                },
                { data: 'ofrNo', className: 'text-center' },
                { data: 'jobNo', className: 'text-start' },
                { data: 'shipmentMode', className: 'text-center' },
                { data: 'jobDate', className: 'text-center', render: function (v) { return C().fmtDate(v); } },
                { data: 'customerName', className: 'text-start' },
                { data: 'docReceivedDate', className: 'text-center', render: function (v) { return C().fmtDate(v); } },
                { data: 'invoice', className: 'text-start' }
            ]
        });
    }

    function initHistoryTable() {
        historyTable = $('#fa-history-table').DataTable({
            processing: true,
            serverSide: true,
            pageLength: 10,
            lengthMenu: [10, 25, 50, 100],
            order: [[1, 'desc']],
            ajax: {
                url: '/OFRApproval/GetFinalApprovalHistory',
                type: 'POST',
                data: function (d) {
                    return {
                        draw: d.draw,
                        pageNumber: Math.floor(d.start / d.length) + 1,
                        pageSize: d.length,
                        searchTerm: d.search.value,
                        sortColumn: d.columns[d.order[0].column].data,
                        sortOrder: d.order[0].dir,
                        statusFilter: $('#fa-hist-status').val() || '',
                        dateFrom: $('#fa-hist-dateFrom').val() || '',
                        dateTo: $('#fa-hist-dateTo').val() || ''
                    };
                }
            },
            columns: [
                {
                    data: 'ofrNo',
                    orderable: false,
                    className: 'text-center',
                    render: function (data) {
                        return `<input type="checkbox" class="form-check-input fa-hist-checkbox" name="faHistSelect" value="${C().esc(data)}" aria-label="Select ${C().esc(data)}" />`;
                    }
                },
                {
                    data: 'ofrNo',
                    className: 'text-center',
                    render: function (data) {
                        return `<a href="javascript:void(0)" class="fw-semibold text-primary text-decoration-underline fa-hist-ofr-link" data-ofr="${C().esc(data)}">${C().esc(data)}</a>`;
                    }
                },
                { data: 'ofrDate', className: 'text-center', render: function (v) { return C().fmtDate(v); } },
                { data: 'jobNo', className: 'text-start' },
                { data: 'customerName', className: 'text-start' },
                { data: 'serviceType', className: 'text-center' },
                {
                    data: 'approvalStatus',
                    className: 'text-center',
                    render: function (data) {
                        const cls = data === 'Approved' ? 'bg-success' : (data === 'Cancelled' ? 'bg-danger' : 'bg-secondary');
                        return `<span class="badge ${cls}">${C().esc(data)}</span>`;
                    }
                },
                { data: 'checkForwardReviewed', className: 'text-center' },
                { data: 'ofrDisburseStatus', className: 'text-center' },
                { data: 'remarks', className: 'text-start' },
                { data: 'isReviewed', className: 'text-center' },
                { data: 'entryUser', className: 'text-start' },
                { data: 'entryDate', className: 'text-center', render: function (v) { return C().fmtDate(v); } }
            ]
        });
    }

    function recalcTotals() {
        const groupAppTotals = {};
        let grandReq = 0;
        let grandFwd = 0;
        let grandApp = 0;

        $('#fa-details-tbody tr[data-id]').each(function () {
            const $tr = $(this);
            const svc = $tr.data('service-type') || 'General';
            const req = parseFloat($tr.data('req')) || 0;
            const fwd = parseFloat($tr.data('fwd')) || 0;
            const app = parseFloat($tr.find('.fa-app-input').val()) || 0;

            grandReq += req;
            grandFwd += fwd;
            grandApp += app;
            groupAppTotals[svc] = (groupAppTotals[svc] || 0) + app;
        });

        $('#fa-details-tbody tr.subtotal-row').each(function () {
            const svc = $(this).data('service-type') || 'General';
            $(this).find('.subtotal-app').text(C().fmtMoney(groupAppTotals[svc] || 0));
        });

        $('#fa-details-tbody .grand-total-req').text(C().fmtMoney(grandReq));
        $('#fa-details-tbody .grand-total-fwd').text(C().fmtMoney(grandFwd));
        $('#fa-details-tbody .grand-total-app').text(C().fmtMoney(grandApp));
    }

    function loadOfrDetail(ofrNo) {
        if (!ofrNo) return;
        $.get('/OFRApproval/GetFinalApprovalDetail', { ofrNo: ofrNo }, function (res) {
            if (!res || !res.success || !res.data) {
                toastr.error((res && res.message) || 'Failed to load requisition details.');
                return;
            }
            const d = res.data;
            $('#fa-ofrNo').val(d.ofrNo || '');
            $('#fa-ofrDate').val(C().fmtDate(d.ofrDate));
            $('#fa-branchName').val(d.branchName || '');
            $('#fa-serviceType').val(d.serviceType || '');
            $('#fa-jobNo').val(d.jobNo || '');
            $('#fa-customerName').val(d.customerName || '');
            $('#fa-qty').val(C().fmtQtyUnit(d.quantity, d.quantityUnit));
            $('#fa-weight').val(C().fmtQtyUnit(d.weight, d.weightUnit));
            $('#fa-invoiceNo').val(d.invoiceNo || '');
            $('#fa-materialDesc').val(d.materialDescription || '');
            $('#fa-approvalStatus').val(d.approvalStatus || 'Approved');
            $('#fa-remarks').val(d.remarks || '');
            $('#fa-isReviewed').prop('checked', !!d.isReviewed);

            const $tbody = $('#fa-details-tbody').empty();
            if (!d.details || !d.details.length) {
                $tbody.append('<tr><td colspan="8" class="text-center text-muted py-3 fw-normal">No expense lines found.</td></tr>');
            } else {
                const groups = C().groupByServiceType(d.details);
                let sn = 0;
                groups.forEach(function (grp) {
                    let subReq = 0;
                    let subFwd = 0;
                    let subApp = 0;
                    grp.items.forEach(function (item) {
                        sn++;
                        subReq += parseFloat(item.reqAmount) || 0;
                        subFwd += parseFloat(item.forwardAmount) || 0;
                        subApp += parseFloat(item.approvedAmount) || 0;
                        $tbody.append(`
                            <tr data-id="${C().esc(item.ofrDetailsID)}" data-req="${item.reqAmount}" data-fwd="${item.forwardAmount}" data-service-type="${C().esc(grp.serviceType)}">
                                <td class="text-center">${sn}</td>
                                <td>${C().esc(item.expenseHeadName)}</td>
                                <td class="text-center">${C().esc(item.isReceiptable)}</td>
                                <td class="text-center">${C().esc(item.serviceTypeName)}</td>
                                <td>${C().esc(item.remarks)}</td>
                                <td class="text-end tabular-nums">${C().fmtMoney(item.reqAmount)}</td>
                                <td class="text-end tabular-nums">${C().fmtMoney(item.forwardAmount)}</td>
                                <td>
                                    <input type="number" step="0.01" min="0"
                                           class="form-control form-control-sm text-end tabular-nums fa-app-input"
                                           aria-label="Approved Amount for ${C().esc(item.expenseHeadName)}"
                                           value="${C().fmtNumericValue(item.approvedAmount)}" />
                                </td>
                            </tr>
                        `);
                    });
                    $tbody.append(`
                        <tr class="subtotal-row table-light fw-bold" data-service-type="${C().esc(grp.serviceType)}">
                            <td colspan="5" class="text-end">Sub Total (${C().esc(grp.serviceType)}):</td>
                            <td class="text-end tabular-nums subtotal-req">${C().fmtMoney(subReq)}</td>
                            <td class="text-end tabular-nums subtotal-fwd">${C().fmtMoney(subFwd)}</td>
                            <td class="text-end tabular-nums subtotal-app">${C().fmtMoney(subApp)}</td>
                        </tr>
                    `);
                });
                $tbody.append(`
                    <tr class="grand-total-row table-secondary fw-bold">
                        <td colspan="5" class="text-end">Grand Total:</td>
                        <td class="text-end tabular-nums grand-total-req">0.00</td>
                        <td class="text-end tabular-nums grand-total-fwd">0.00</td>
                        <td class="text-end tabular-nums grand-total-app">0.00</td>
                    </tr>
                `);
                recalcTotals();
            }
        }).fail(function () {
            toastr.error('Error fetching requisition details.');
        });
    }

    function clearForm() {
        $('#fa-ofrNo, #fa-ofrDate, #fa-branchName, #fa-serviceType, #fa-jobNo, #fa-customerName, #fa-qty, #fa-weight, #fa-invoiceNo, #fa-materialDesc, #fa-remarks').val('');
        $('#fa-approvalStatus').val('');
        $('#fa-isReviewed').prop('checked', false);
        $('#fa-details-tbody').html('<tr><td colspan="8" class="text-center text-muted py-3 fw-normal">Select a forwarded requisition from the top grid.</td></tr>');
        $('input[name="faSelect"]').prop('checked', false);
        $('#fa-pending-table tbody tr, #fa-history-table tbody tr').removeClass('table-active');
    }

    function save() {
        const ofrNo = $('#fa-ofrNo').val();
        if (!ofrNo) {
            toastr.warning('Please select a requisition from the list first.');
            return;
        }
        const status = $('#fa-approvalStatus').val();
        if (!status) {
            toastr.warning('Please select Approval Status (Approved or Cancelled).');
            $('#fa-approvalStatus').focus();
            return;
        }

        const details = [];
        $('#fa-details-tbody tr[data-id]').each(function () {
            details.push({
                ofrDetailsID: $(this).data('id'),
                approvedAmount: parseFloat($(this).find('.fa-app-input').val()) || 0
            });
        });

        const payload = {
            ofrNo: ofrNo,
            jobNo: $('#fa-jobNo').val() || '',
            approvalStatus: status,
            remarks: $('#fa-remarks').val() || '',
            isReviewed: $('#fa-isReviewed').is(':checked'),
            details: details
        };

        const $btns = $('#fa-save-btn, #fa-bottom-save-btn');
        $btns.each(function () { C().setButtonSaving($(this), true); });
        $.ajax({
            url: '/OFRApproval/SaveFinalApproval',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(payload),
            success: function (res) {
                $btns.each(function () { C().setButtonSaving($(this), false); });
                if (res && res.success) {
                    toastr.success(res.message || 'Final Approval saved successfully.');
                    clearForm();
                    if (pendingTable) pendingTable.ajax.reload();
                    if (historyTable) historyTable.ajax.reload();
                } else {
                    toastr.error((res && res.message) || 'Save failed.');
                }
            },
            error: function () {
                $btns.each(function () { C().setButtonSaving($(this), false); });
                toastr.error('An error occurred while saving Final Approval.');
            }
        });
    }

    function bindEvents() {
        $('#fa-hist-search-btn').on('click', function () {
            if (historyTable) historyTable.ajax.reload();
        });

        C().bindRowClickSelect('#fa-pending-table', '.fa-select-radio');

        $(document).on('change', '.fa-select-radio', function () {
            $('#fa-history-table tbody tr').removeClass('table-active');
            C().highlightSelectedRow($(this), '#fa-pending-table');
            loadOfrDetail($(this).val());
        });

        $(document).on('click', '.fa-hist-ofr-link', function (e) {
            e.preventDefault();
            const ofrNo = $(this).data('ofr');
            $('input[name="faSelect"]').prop('checked', false);
            $('#fa-pending-table tbody tr').removeClass('table-active');
            $('#fa-history-table tbody tr').removeClass('table-active');
            $(this).closest('tr').addClass('table-active');
            loadOfrDetail(ofrNo);
        });

        $(document).on('input', '.fa-app-input', recalcTotals);

        $('#fa-save-btn, #fa-bottom-save-btn').on('click', save);
        $('#fa-clear-btn').on('click', clearForm);
    }

    return {
        init: function () {
            if (initialized) {
                if (pendingTable) pendingTable.ajax.reload(null, false);
                if (historyTable) historyTable.columns.adjust();
                return;
            }
            initialized = true;
            C().initFilterControls('fa', function () {
                if (pendingTable) pendingTable.ajax.reload();
            });
            initPendingTable();
            initHistoryTable();
            bindEvents();
        }
    };
})();
