window.OfrDisburseAccount = (function () {
    let initialized = false;
    let pendingTable = null;
    let historyTable = null;

    function C() { return window.OfrApprovalCommon; }

    function buildBankOptionsHtml(selectedVal) {
        const banks = (window.OfrApprovalConfig && window.OfrApprovalConfig.bankAccounts) || [];
        let html = '<option value="">-- Select Bank --</option>';
        banks.forEach(function (b) {
            const val = b.Value || b.value || '';
            const txt = b.Text || b.text || val;
            const sel = val === selectedVal ? 'selected' : '';
            html += `<option value="${C().esc(val)}" ${sel}>${C().esc(txt)}</option>`;
        });
        return html;
    }

    function populatePaidTo($paidToSelect, paidAsVal, selectedPaidTo) {
        if (!paidAsVal) {
            $paidToSelect.empty().append('<option value="">-- Select --</option>');
            return;
        }
        $.get('/OFRApproval/GetPaidToOptions', { paidAs: paidAsVal }, function (items) {
            $paidToSelect.empty().append('<option value="">-- Select --</option>');
            (items || []).forEach(function (it) {
                const val = it.value || it.Value || '';
                const txt = it.text || it.Text || val;
                const sel = val === selectedPaidTo ? 'selected' : '';
                $paidToSelect.append(`<option value="${C().esc(val)}" ${sel}>${C().esc(txt)}</option>`);
            });
        });
    }

    function initPendingTable() {
        pendingTable = $('#da-pending-table').DataTable({
            processing: true,
            serverSide: true,
            pageLength: 5,
            lengthMenu: [5, 10, 25, 50],
            order: [[4, 'desc']],
            ajax: {
                url: '/OFRApproval/GetDisbursePending',
                type: 'POST',
                data: function (d) {
                    return {
                        draw: d.draw,
                        pageNumber: Math.floor(d.start / d.length) + 1,
                        pageSize: d.length,
                        searchTerm: d.search.value,
                        sortColumn: d.columns[d.order[0].column].data,
                        sortOrder: d.order[0].dir,
                        customerId: $('#da-customer').val() || '',
                        shipmentModeId: $('#da-shipmentMode').val() || '',
                        branch: $('#da-branch').val() || '',
                        port: $('#da-port').val() || '',
                        dateFrom: $('#da-dateFrom').val() || '',
                        dateTo: $('#da-dateTo').val() || ''
                    };
                }
            },
            columns: [
                {
                    data: 'ofrNo',
                    orderable: false,
                    className: 'text-center',
                    render: function (data) {
                        return `<input type="radio" class="form-check-input da-select-radio" name="daSelect" value="${C().esc(data)}" aria-label="Select ${C().esc(data)}" />`;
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
        historyTable = $('#da-history-table').DataTable({
            processing: true,
            serverSide: true,
            pageLength: 10,
            lengthMenu: [10, 25, 50, 100],
            order: [[1, 'desc']],
            ajax: {
                url: '/OFRApproval/GetDisburseHistory',
                type: 'POST',
                data: function (d) {
                    return {
                        draw: d.draw,
                        pageNumber: Math.floor(d.start / d.length) + 1,
                        pageSize: d.length,
                        searchTerm: d.search.value,
                        sortColumn: d.columns[d.order[0].column].data,
                        sortOrder: d.order[0].dir,
                        statusFilter: $('#da-hist-status').val() || '',
                        dateFrom: $('#da-hist-dateFrom').val() || '',
                        dateTo: $('#da-hist-dateTo').val() || ''
                    };
                }
            },
            columns: [
                {
                    data: 'ofrNo',
                    orderable: false,
                    className: 'text-center',
                    render: function (data) {
                        return `<input type="checkbox" class="form-check-input da-hist-checkbox" name="daHistSelect" value="${C().esc(data)}" aria-label="Select ${C().esc(data)}" />`;
                    }
                },
                {
                    data: 'ofrNo',
                    className: 'text-center',
                    render: function (data) {
                        return `<a href="javascript:void(0)" class="fw-semibold text-primary text-decoration-underline da-hist-ofr-link" data-ofr="${C().esc(data)}">${C().esc(data)}</a>`;
                    }
                },
                { data: 'disburseDate', className: 'text-center', render: function (v) { return C().fmtDate(v); } },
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
                { data: 'finalApprovalReviewed', className: 'text-center' },
                { data: 'accountantName', className: 'text-start' },
                {
                    data: 'voucherNo',
                    className: 'text-center',
                    render: function (data) {
                        return data ? `<span class="fw-semibold text-primary tabular-nums">${C().esc(data)}</span>` : '<span class="text-muted">-</span>';
                    }
                },
                { data: 'checkStatus', className: 'text-center' },
                { data: 'reviewNotes', className: 'text-start' },
                { data: 'isCheckReviewed', className: 'text-center' }
            ]
        });
    }

    function loadOfrDetail(ofrNo) {
        if (!ofrNo) return;
        $.get('/OFRApproval/GetDisburseDetail', { ofrNo: ofrNo }, function (res) {
            if (!res || !res.success || !res.data) {
                toastr.error((res && res.message) || 'Failed to load requisition details.');
                return;
            }
            const d = res.data;
            $('#da-ofrNo').val(d.ofrNo || '');
            $('#da-ofrDate').val(C().fmtDate(d.ofrDate));
            $('#da-branchName').val(d.branchName || '');
            $('#da-serviceType').val(d.serviceType || '');
            $('#da-jobNo').val(d.jobNo || '');
            $('#da-customerName').val(d.customerName || '');
            $('#da-qty').val(C().fmtQtyUnit(d.quantity, d.quantityUnit));
            $('#da-weight').val(C().fmtQtyUnit(d.weight, d.weightUnit));
            $('#da-invoiceNo').val(d.invoiceNo || '');
            $('#da-materialDesc').val(d.materialDescription || '');
            $('#da-approvalStatus').val(d.approvalStatus || 'Approved');
            $('#da-disburseDate').val(C().fmtInputDate(d.disburseDate));
            $('#da-remarks').val(d.remarks || '');
            $('#da-isVoucherCheckReviewed').prop('checked', !!d.isVoucherCheckReviewed);

            $('#da-bulk-mode').val('Cash');
            $('#da-bulk-bank').html(buildBankOptionsHtml('')).prop('disabled', true);
            $('#da-bulk-paidas').val('01');
            populatePaidTo($('#da-bulk-paidto'), '01', d.defaultPaidTo || '');

            const $tbody = $('#da-details-tbody').empty();
            if (!d.details || !d.details.length) {
                $tbody.append('<tr><td colspan="9" class="text-center text-muted py-3 fw-normal">No expense lines found.</td></tr>');
            } else {
                const groups = C().groupByServiceType(d.details);
                let sn = 0;
                let grandApproved = 0;

                groups.forEach(function (grp) {
                    let subApproved = 0;
                    grp.items.forEach(function (item) {
                        sn++;
                        const amt = parseFloat(item.approvedAmount) || 0;
                        subApproved += amt;
                        grandApproved += amt;
                        const mode = item.paymentMode || 'Cash';
                        const isBank = mode === 'Bank';
                        const paidAs = item.paidAs != null ? item.paidAs : '01';

                        const $tr = $(`
                            <tr data-id="${C().esc(item.ofrDetailsID)}" data-service-type="${C().esc(grp.serviceType)}">
                                <td class="text-center">${sn}</td>
                                <td>${C().esc(item.expenseHeadName)}</td>
                                <td class="text-center">${C().esc(item.isReceiptable)}</td>
                                <td class="text-center">${C().esc(item.serviceTypeName)}</td>
                                <td class="text-end tabular-nums fw-semibold">${C().fmtMoney(amt)}</td>
                                <td>
                                    <select class="form-select form-select-sm da-mode-select" aria-label="Payment Mode">
                                        <option value="None" ${mode === 'None' ? 'selected' : ''}>None</option>
                                        <option value="Cash" ${mode === 'Cash' ? 'selected' : ''}>Cash</option>
                                        <option value="Bank" ${mode === 'Bank' ? 'selected' : ''}>Bank</option>
                                    </select>
                                </td>
                                <td>
                                    <select class="form-select form-select-sm da-bank-select" aria-label="Bank Account" ${isBank ? '' : 'disabled'}>
                                        ${buildBankOptionsHtml(item.bankAccount)}
                                    </select>
                                </td>
                                <td>
                                    <select class="form-select form-select-sm da-paidas-select" aria-label="Paid As">
                                        <option value="">-- Select --</option>
                                        <option value="01" ${paidAs === '01' ? 'selected' : ''}>Advance to Employees</option>
                                        <option value="02" ${paidAs === '02' ? 'selected' : ''}>Payable / Vendor</option>
                                        <option value="03" ${paidAs === '03' ? 'selected' : ''}>Other Employee</option>
                                        <option value="02" ${paidAs === '02' ? 'selected' : ''}>Payable / Prepaid Expense</option>
                                        <option value="03" ${paidAs === '03' ? 'selected' : ''}>Advance to Vendor</option>
                                    </select>
                                </td>
                                <td>
                                    <select class="form-select form-select-sm da-paidto-select" aria-label="Paid To">
                                        <option value="">-- Select --</option>
                                    </select>
                                </td>
                            </tr>
                        `);
                        $tbody.append($tr);
                        populatePaidTo($tr.find('.da-paidto-select'), paidAs, item.paidTo);
                    });
                    $tbody.append(`
                        <tr class="subtotal-row table-light fw-bold" data-service-type="${C().esc(grp.serviceType)}">
                            <td colspan="4" class="text-end">Sub Total (${C().esc(grp.serviceType)}):</td>
                            <td class="text-end tabular-nums">${C().fmtMoney(subApproved)}</td>
                            <td colspan="4"></td>
                        </tr>
                    `);
                });
                $tbody.append(`
                    <tr class="grand-total-row table-secondary fw-bold">
                        <td colspan="4" class="text-end">Grand Total:</td>
                        <td class="text-end tabular-nums">${C().fmtMoney(grandApproved)}</td>
                        <td colspan="4"></td>
                    </tr>
                `);
            }
        }).fail(function () {
            toastr.error('Error fetching disbursement details.');
        });
    }

    function clearForm() {
        $('#da-ofrNo, #da-ofrDate, #da-branchName, #da-serviceType, #da-jobNo, #da-customerName, #da-qty, #da-weight, #da-invoiceNo, #da-materialDesc, #da-remarks').val('');
        $('#da-approvalStatus').val('');
        $('#da-disburseDate').val(C().fmtInputDate(null));
        $('#da-isVoucherCheckReviewed').prop('checked', false);
        $('#da-details-tbody').html('<tr><td colspan="9" class="text-center text-muted py-3 fw-normal">Select a final-approved requisition from the top grid.</td></tr>');
        $('input[name="daSelect"]').prop('checked', false);
        $('#da-pending-table tbody tr, #da-history-table tbody tr').removeClass('table-active');
    }

    function save() {
        const ofrNo = $('#da-ofrNo').val();
        if (!ofrNo) {
            toastr.warning('Please select a requisition from the list first.');
            return;
        }
        const status = $('#da-approvalStatus').val();
        if (!status) {
            toastr.warning('Please select Approval Status (Approved or Cancelled).');
            $('#da-approvalStatus').focus();
            return;
        }

        const details = [];
        $('#da-details-tbody tr[data-id]').each(function () {
            const $tr = $(this);
            details.push({
                ofrDetailsID: $tr.data('id'),
                paymentMode: $tr.find('.da-mode-select').val() || 'Cash',
                bankAccount: $tr.find('.da-bank-select').val() || '',
                paidAs: $tr.find('.da-paidas-select').val() || '',
                paidTo: $tr.find('.da-paidto-select').val() || ''
            });
        });

        const payload = {
            ofrNo: ofrNo,
            jobNo: $('#da-jobNo').val() || '',
            approvalStatus: status,
            disburseDate: $('#da-disburseDate').val() || null,
            remarks: $('#da-remarks').val() || '',
            isVoucherCheckReviewed: $('#da-isVoucherCheckReviewed').is(':checked'),
            details: details
        };

        const $btns = $('#da-save-btn, #da-bottom-save-btn');
        $btns.each(function () { C().setButtonSaving($(this), true); });
        $.ajax({
            url: '/OFRApproval/SaveDisburseAccount',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(payload),
            success: function (res) {
                $btns.each(function () { C().setButtonSaving($(this), false); });
                if (res && res.success) {
                    toastr.success(res.message || 'Disbursement saved successfully.');
                    clearForm();
                    if (pendingTable) pendingTable.ajax.reload();
                    if (historyTable) historyTable.ajax.reload();
                } else {
                    toastr.error((res && res.message) || 'Save failed.');
                }
            },
            error: function () {
                $btns.each(function () { C().setButtonSaving($(this), false); });
                toastr.error('An error occurred while saving Disbursement.');
            }
        });
    }

    function bindEvents() {
        $('#da-hist-search-btn').on('click', function () {
            if (historyTable) historyTable.ajax.reload();
        });

        C().bindRowClickSelect('#da-pending-table', '.da-select-radio');

        $(document).on('change', '.da-select-radio', function () {
            $('#da-history-table tbody tr').removeClass('table-active');
            C().highlightSelectedRow($(this), '#da-pending-table');
            loadOfrDetail($(this).val());
        });

        $(document).on('click', '.da-hist-ofr-link', function (e) {
            e.preventDefault();
            const ofrNo = $(this).data('ofr');
            $('input[name="daSelect"]').prop('checked', false);
            $('#da-pending-table tbody tr').removeClass('table-active');
            $('#da-history-table tbody tr').removeClass('table-active');
            $(this).closest('tr').addClass('table-active');
            loadOfrDetail(ofrNo);
        });

        $(document).on('change', '.da-mode-select', function () {
            const isBank = $(this).val() === 'Bank';
            const $bank = $(this).closest('tr').find('.da-bank-select');
            $bank.prop('disabled', !isBank);
            if (!isBank) $bank.val('');
        });

        $(document).on('change', '.da-paidas-select', function () {
            const paidAsVal = $(this).val();
            const $paidTo = $(this).closest('tr').find('.da-paidto-select');
            populatePaidTo($paidTo, paidAsVal, '');
        });

        $('#da-bulk-mode').on('change', function () {
            const isBank = $(this).val() === 'Bank';
            $('#da-bulk-bank').prop('disabled', !isBank);
            if (!isBank) $('#da-bulk-bank').val('');
        });

        $('#da-bulk-paidas').on('change', function () {
            populatePaidTo($('#da-bulk-paidto'), $(this).val(), '');
        });

        $('#da-bulk-apply-btn').on('click', function () {
            const $rows = $('#da-details-tbody tr[data-id]');
            if (!$rows.length) {
                toastr.warning('Please select a requisition first.');
                return;
            }
            const mode = $('#da-bulk-mode').val() || 'Cash';
            const bank = $('#da-bulk-bank').val() || '';
            const paidAs = $('#da-bulk-paidas').val() || '01';
            const paidTo = $('#da-bulk-paidto').val() || '';
            const paidToOptionsHtml = $('#da-bulk-paidto').html();

            $rows.each(function () {
                const $tr = $(this);
                $tr.find('.da-mode-select').val(mode);
                const $bankSel = $tr.find('.da-bank-select');
                $bankSel.prop('disabled', mode !== 'Bank').val(mode === 'Bank' ? bank : '');
                $tr.find('.da-paidas-select').val(paidAs);
                $tr.find('.da-paidto-select').html(paidToOptionsHtml).val(paidTo);
            });
            toastr.info('Applied payment settings to all rows.');
        });

        $('#da-save-btn, #da-bottom-save-btn').on('click', save);
        $('#da-clear-btn').on('click', clearForm);
    }

    return {
        init: function () {
            if (initialized) {
                if (pendingTable) pendingTable.ajax.reload(null, false);
                if (historyTable) historyTable.columns.adjust();
                return;
            }
            initialized = true;
            $('#da-disburseDate').val(C().fmtInputDate(null));
            C().initFilterControls('da', function () {
                if (pendingTable) pendingTable.ajax.reload();
            });
            initPendingTable();
            initHistoryTable();
            bindEvents();
        }
    };
})();
