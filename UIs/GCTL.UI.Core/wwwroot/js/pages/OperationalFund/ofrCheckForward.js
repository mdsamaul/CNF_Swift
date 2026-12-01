window.OfrCheckForward = (function () {
    let initialized = false;
    let pendingTable = null;
    let historyTable = null;

    function C() { return window.OfrApprovalCommon; }

    function initPendingTable() {
        pendingTable = $('#cf-pending-table').DataTable({
            processing: true,
            serverSide: true,
            pageLength: 5,
            lengthMenu: [5, 10, 25, 50],
            order: [[4, 'desc']],
            ajax: {
                url: '/OFRApproval/GetCheckForwardPending',
                type: 'POST',
                data: function (d) {
                    return {
                        draw: d.draw,
                        pageNumber: Math.floor(d.start / d.length) + 1,
                        pageSize: d.length,
                        searchTerm: d.search.value,
                        sortColumn: d.columns[d.order[0].column].data,
                        sortOrder: d.order[0].dir,
                        customerId: $('#cf-customer').val() || '',
                        shipmentModeId: $('#cf-shipmentMode').val() || '',
                        branch: $('#cf-branch').val() || '',
                        port: $('#cf-port').val() || '',
                        dateFrom: $('#cf-dateFrom').val() || '',
                        dateTo: $('#cf-dateTo').val() || ''
                    };
                }
            },
            columns: [
                {
                    data: 'ofrNo',
                    orderable: false,
                    className: 'text-center',
                    render: function (data) {
                        return `<input type="radio" class="form-check-input cf-select-radio" name="cfSelect" value="${C().esc(data)}" aria-label="Select ${C().esc(data)}" />`;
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
        historyTable = $('#cf-history-table').DataTable({
            processing: true,
            serverSide: true,
            pageLength: 10,
            lengthMenu: [10, 25, 50, 100],
            order: [[1, 'desc']],
            ajax: {
                url: '/OFRApproval/GetCheckForwardHistory',
                type: 'POST',
                data: function (d) {
                    return {
                        draw: d.draw,
                        pageNumber: Math.floor(d.start / d.length) + 1,
                        pageSize: d.length,
                        searchTerm: d.search.value,
                        sortColumn: d.columns[d.order[0].column].data,
                        sortOrder: d.order[0].dir,
                        statusFilter: $('#cf-hist-status').val() || '',
                        dateFrom: $('#cf-hist-dateFrom').val() || '',
                        dateTo: $('#cf-hist-dateTo').val() || ''
                    };
                }
            },
            columns: [
                {
                    data: 'ofrNo',
                    orderable: false,
                    className: 'text-center',
                    render: function (data) {
                        return `<input type="checkbox" class="form-check-input cf-hist-checkbox" name="cfHistSelect" value="${C().esc(data)}" aria-label="Select ${C().esc(data)}" />`;
                    }
                },
                {
                    data: 'ofrNo',
                    className: 'text-center',
                    render: function (data) {
                        return `<a href="javascript:void(0)" class="fw-semibold text-primary text-decoration-underline cf-hist-ofr-link" data-ofr="${C().esc(data)}">${C().esc(data)}</a>`;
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
                { data: 'ofrFinalApprovalStatus', className: 'text-center' },
                { data: 'remarks', className: 'text-start' },
                { data: 'isReviewed', className: 'text-center' },
                { data: 'entryUser', className: 'text-start' },
                { data: 'entryDate', className: 'text-center', render: function (v) { return C().fmtDate(v); } }
            ]
        });
    }

    function recalcTotals() {
        const groupFwdTotals = {};
        let grandReq = 0;
        let grandFwd = 0;

        $('#cf-details-tbody tr[data-id]').each(function () {
            const $tr = $(this);
            const svc = $tr.data('service-type') || 'General';
            const req = parseFloat($tr.data('req')) || 0;
            const fwd = parseFloat($tr.find('.cf-fwd-input').val()) || 0;

            grandReq += req;
            grandFwd += fwd;
            groupFwdTotals[svc] = (groupFwdTotals[svc] || 0) + fwd;
        });

        $('#cf-details-tbody tr.subtotal-row').each(function () {
            const svc = $(this).data('service-type') || 'General';
            $(this).find('.subtotal-fwd').text(C().fmtMoney(groupFwdTotals[svc] || 0));
        });

        $('#cf-details-tbody .grand-total-req').text(C().fmtMoney(grandReq));
        $('#cf-details-tbody .grand-total-fwd').text(C().fmtMoney(grandFwd));
    }

    function loadOfrDetail(ofrNo) {
        if (!ofrNo) return;
        $.get('/OFRApproval/GetCheckForwardDetail', { ofrNo: ofrNo }, function (res) {
            if (!res || !res.success || !res.data) {
                toastr.error((res && res.message) || 'Failed to load requisition details.');
                return;
            }
            const d = res.data;
            $('#cf-ofrNo').val(d.ofrNo || '');
            $('#cf-ofrDate').val(C().fmtDate(d.ofrDate));
            $('#cf-branchName').val(d.branchName || '');
            $('#cf-serviceType').val(d.serviceType || '');
            $('#cf-jobNo').val(d.jobNo || '');
            $('#cf-customerName').val(d.customerName || '');
            $('#cf-qty').val(C().fmtQtyUnit(d.quantity, d.quantityUnit));
            $('#cf-weight').val(C().fmtQtyUnit(d.weight, d.weightUnit));
            $('#cf-invoiceNo').val(d.invoiceNo || '');
            $('#cf-materialDesc').val(d.materialDescription || '');
            $('#cf-approvalStatus').val(d.approvalStatus || 'Approved');
            $('#cf-serviceProvidedBy').val(d.serviceProvidedBy || '');
            $('#cf-remarks').val(d.remarks || '');
            $('#cf-isReviewed').prop('checked', !!d.isReviewed);

            const $tbody = $('#cf-details-tbody').empty();
            if (!d.details || !d.details.length) {
                $tbody.append('<tr><td colspan="7" class="text-center text-muted py-3 fw-normal">No expense lines found.</td></tr>');
            } else {
                const groups = C().groupByServiceType(d.details);
                let sn = 0;
                groups.forEach(function (grp) {
                    let subReq = 0;
                    let subFwd = 0;
                    grp.items.forEach(function (item) {
                        sn++;
                        subReq += parseFloat(item.reqAmount) || 0;
                        subFwd += parseFloat(item.forwardAmount) || 0;
                        $tbody.append(`
                            <tr data-id="${C().esc(item.ofrDetailsID)}" data-req="${item.reqAmount}" data-service-type="${C().esc(grp.serviceType)}">
                                <td class="text-center">${sn}</td>
                                <td>${C().esc(item.expenseHeadName)}</td>
                                <td class="text-center">${C().esc(item.isReceiptable)}</td>
                                <td class="text-center">${C().esc(item.serviceTypeName)}</td>
                                <td>${C().esc(item.remarks)}</td>
                                <td class="text-end tabular-nums">${C().fmtMoney(item.reqAmount)}</td>
                                <td>
                                    <input type="number" step="0.01" min="0"
                                           class="form-control form-control-sm text-end tabular-nums cf-fwd-input"
                                           aria-label="Forward Amount for ${C().esc(item.expenseHeadName)}"
                                           value="${C().fmtNumericValue(item.forwardAmount)}" />
                                </td>
                            </tr>
                        `);
                    });
                    $tbody.append(`
                        <tr class="subtotal-row table-light fw-bold" data-service-type="${C().esc(grp.serviceType)}">
                            <td colspan="5" class="text-end">Sub Total (${C().esc(grp.serviceType)}):</td>
                            <td class="text-end tabular-nums subtotal-req">${C().fmtMoney(subReq)}</td>
                            <td class="text-end tabular-nums subtotal-fwd">${C().fmtMoney(subFwd)}</td>
                        </tr>
                    `);
                });
                $tbody.append(`
                    <tr class="grand-total-row table-secondary fw-bold">
                        <td colspan="5" class="text-end">Grand Total:</td>
                        <td class="text-end tabular-nums grand-total-req">0.00</td>
                        <td class="text-end tabular-nums grand-total-fwd">0.00</td>
                    </tr>
                `);
                recalcTotals();
            }
        }).fail(function () {
            toastr.error('Error fetching requisition details.');
        });
    }

    function clearForm() {
        $('#cf-ofrNo, #cf-ofrDate, #cf-branchName, #cf-serviceType, #cf-jobNo, #cf-customerName, #cf-qty, #cf-weight, #cf-invoiceNo, #cf-materialDesc, #cf-remarks').val('');
        $('#cf-approvalStatus, #cf-serviceProvidedBy').val('');
        $('#cf-isReviewed').prop('checked', false);
        $('#cf-details-tbody').html('<tr><td colspan="7" class="text-center text-muted py-3 fw-normal">Select a requisition from the top grid.</td></tr>');
        $('input[name="cfSelect"]').prop('checked', false);
        $('#cf-pending-table tbody tr, #cf-history-table tbody tr').removeClass('table-active');
    }

    function save() {
        const ofrNo = $('#cf-ofrNo').val();
        if (!ofrNo) {
            toastr.warning('Please select a requisition from the list first.');
            return;
        }
        const status = $('#cf-approvalStatus').val();
        if (!status) {
            toastr.warning('Please select Approval Status (Approved or Cancelled).');
            $('#cf-approvalStatus').focus();
            return;
        }

        const details = [];
        $('#cf-details-tbody tr[data-id]').each(function () {
            details.push({
                ofrDetailsID: $(this).data('id'),
                forwardAmount: parseFloat($(this).find('.cf-fwd-input').val()) || 0
            });
        });

        const payload = {
            ofrNo: ofrNo,
            jobNo: $('#cf-jobNo').val() || '',
            approvalStatus: status,
            remarks: $('#cf-remarks').val() || '',
            serviceProvidedBy: $('#cf-serviceProvidedBy').val() || '',
            isReviewed: $('#cf-isReviewed').is(':checked'),
            details: details
        };

        const $btns = $('#cf-save-btn, #cf-bottom-save-btn');
        $btns.each(function () { C().setButtonSaving($(this), true); });
        $.ajax({
            url: '/OFRApproval/SaveCheckForward',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(payload),
            success: function (res) {
                $btns.each(function () { C().setButtonSaving($(this), false); });
                if (res && res.success) {
                    toastr.success(res.message || 'Saved successfully.');
                    clearForm();
                    if (pendingTable) pendingTable.ajax.reload();
                    if (historyTable) historyTable.ajax.reload();
                } else {
                    toastr.error((res && res.message) || 'Save failed.');
                }
            },
            error: function () {
                $btns.each(function () { C().setButtonSaving($(this), false); });
                toastr.error('An error occurred while saving Check & Forward.');
            }
        });
    }

    function bindEvents() {
        $('#cf-hist-search-btn').on('click', function () {
            if (historyTable) historyTable.ajax.reload();
        });

        C().bindRowClickSelect('#cf-pending-table', '.cf-select-radio');

        $(document).on('change', '.cf-select-radio', function () {
            $('#cf-history-table tbody tr').removeClass('table-active');
            C().highlightSelectedRow($(this), '#cf-pending-table');
            loadOfrDetail($(this).val());
        });

        $(document).on('click', '.cf-hist-ofr-link', function (e) {
            e.preventDefault();
            const ofrNo = $(this).data('ofr');
            $('input[name="cfSelect"]').prop('checked', false);
            $('#cf-pending-table tbody tr').removeClass('table-active');
            $('#cf-history-table tbody tr').removeClass('table-active');
            $(this).closest('tr').addClass('table-active');
            loadOfrDetail(ofrNo);
        });

        $(document).on('input', '.cf-fwd-input', recalcTotals);

        $('#cf-save-btn, #cf-bottom-save-btn').on('click', save);
        $('#cf-clear-btn').on('click', clearForm);
    }

    return {
        init: function () {
            if (initialized) {
                if (pendingTable) pendingTable.columns.adjust();
                if (historyTable) historyTable.columns.adjust();
                return;
            }
            initialized = true;
            C().initFilterControls('cf', function () {
                if (pendingTable) pendingTable.ajax.reload();
            });
            initPendingTable();
            initHistoryTable();
            bindEvents();
        }
    };
})();
