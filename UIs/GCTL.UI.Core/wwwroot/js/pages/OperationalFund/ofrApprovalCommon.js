window.OfrApprovalCommon = (function () {
    const dateFormatter = new Intl.DateTimeFormat('en-GB', {
        day: '2-digit',
        month: '2-digit',
        year: 'numeric'
    });

    const moneyFormatter = new Intl.NumberFormat('en-US', {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2
    });

    function fmtDate(val) {
        if (!val) return '';
        const d = new Date(val);
        if (isNaN(d.getTime())) return String(val);
        return dateFormatter.format(d);
    }

    function fmtInputDate(val) {
        if (!val) return new Date().toISOString().split('T')[0];
        const d = new Date(val);
        return isNaN(d.getTime()) ? new Date().toISOString().split('T')[0] : d.toISOString().split('T')[0];
    }

    function fmtMoney(val) {
        const n = parseFloat(val);
        return isNaN(n) ? '0.00' : moneyFormatter.format(n);
    }

    function fmtNumericValue(val) {
        const n = parseFloat(val);
        return isNaN(n) ? '0.00' : n.toFixed(2);
    }

    function fmtQtyUnit(val, unit) {
        if (val == null || val === '') return '';
        return unit ? `${val} ${unit}` : String(val);
    }

    function groupByServiceType(details) {
        const groups = [];
        const map = {};
        (details || []).forEach(function (item) {
            const key = item.serviceTypeName || 'General';
            if (!map[key]) {
                map[key] = { serviceType: key, items: [] };
                groups.push(map[key]);
            }
            map[key].items.push(item);
        });
        return groups;
    }

    function esc(str) {
        return $('<div>').text(str == null ? '' : String(str)).html();
    }

    function applyQuickRange(prefix, range) {
        const today = new Date();
        let fromDate = new Date();
        let toDate = new Date();

        switch (range) {
            case 'today':
                break;
            case '7d':
                fromDate.setDate(today.getDate() - 7);
                break;
            case '30d':
                fromDate.setDate(today.getDate() - 30);
                break;
            case '3m':
                fromDate.setMonth(today.getMonth() - 3);
                break;
            case 'this_month':
                fromDate = new Date(today.getFullYear(), today.getMonth(), 1);
                break;
            case 'this_year':
                fromDate = new Date(today.getFullYear(), 0, 1);
                break;
            default:
                fromDate.setMonth(today.getMonth() - 3);
                break;
        }

        const fromStr = fmtDate(fromDate);
        const toStr = fmtDate(toDate);

        const elFrom = document.getElementById(`${prefix}-dateFrom`);
        const elTo = document.getElementById(`${prefix}-dateTo`);
        if (elFrom && elFrom._flatpickr) elFrom._flatpickr.setDate(fromDate, false);
        else $(`#${prefix}-dateFrom`).val(fromStr);

        if (elTo && elTo._flatpickr) elTo._flatpickr.setDate(toDate, false);
        else $(`#${prefix}-dateTo`).val(toStr);
    }

    function initFilterControls(prefix, onReload) {
        if (typeof flatpickr !== 'undefined') {
            [`#${prefix}-dateFrom`, `#${prefix}-dateTo`, `#${prefix}-hist-dateFrom`, `#${prefix}-hist-dateTo`].forEach(function (sel) {
                if ($(sel).length) {
                    flatpickr(sel, { dateFormat: 'd/m/Y', allowInput: true });
                }
            });
        }

        applyQuickRange(prefix, '3m');

        loadDropdown('/OperationFund/GetEmpDD', `#${prefix}-customer`, 'All Customers');
        loadDropdown('/OperationFund/GetShipemtDD', `#${prefix}-shipmentMode`, 'All Modes');
        loadDropdown('/Cascading/GetCompanieBranchSelections', `#${prefix}-branch`, 'All Branches', 'POST');
        loadDropdown('/Cascading/GetPortName', `#${prefix}-port`, 'All Ports');

        $(`#${prefix}-quickRange`).on('change', function () {
            const val = $(this).val();
            if (val) {
                applyQuickRange(prefix, val);
                onReload();
            }
        });

        $(`#${prefix}-customer, #${prefix}-shipmentMode, #${prefix}-branch, #${prefix}-port, #${prefix}-dateFrom, #${prefix}-dateTo`).on('change', onReload);
    }

    function loadDropdown(url, selector, placeholder, method) {
        $.ajax({
            url: url,
            type: method || 'GET',
            success: function (res) {
                const items = Array.isArray(res) ? res : (res && res.data ? res.data : []);
                const $sel = $(selector);
                $sel.empty().append(`<option value="">${esc(placeholder)}</option>`);
                items.forEach(function (it) {
                    const val = it.value !== undefined ? it.value
                        : (it.code !== undefined ? it.code
                        : (it.id !== undefined ? it.id
                        : (it.branchCode !== undefined ? it.branchCode
                        : (it.customerID !== undefined ? it.customerID
                        : (it.expenseTypeID !== undefined ? it.expenseTypeID : '')))));
                    const txt = it.text !== undefined ? it.text
                        : (it.name !== undefined ? it.name
                        : (it.branchName !== undefined ? it.branchName
                        : (it.customerName !== undefined ? it.customerName
                        : (it.expenseType !== undefined ? it.expenseType : val))));
                    if (val !== '' && val != null) {
                        $sel.append(`<option value="${esc(val)}">${esc(txt)}</option>`);
                    }
                });

                const id = $sel.attr('id');
                if (id && typeof window.reinitCustomDropdownById === 'function') {
                    window.reinitCustomDropdownById(id);
                }
            }
        });
    }

    function setButtonSaving($btn, isSaving) {
        if (isSaving) {
            if (!$btn.data('orig-html')) {
                $btn.data('orig-html', $btn.html());
            }
            $btn.prop('disabled', true)
                .html('<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span><span>Saving…</span>');
        } else {
            const orig = $btn.data('orig-html');
            if (orig) $btn.html(orig);
            $btn.prop('disabled', false);
        }
    }

    function bindRowClickSelect(tableSelector, radioSelector) {
        $(document).on('click', `${tableSelector} tbody tr`, function (e) {
            if ($(e.target).is('input, select, textarea, button, a, label')) return;
            const $radio = $(this).find(radioSelector);
            if ($radio.length) {
                $radio.prop('checked', true).trigger('change');
            }
        });
    }

    function highlightSelectedRow($radio, tableSelector) {
        $(`${tableSelector} tbody tr`).removeClass('table-active');
        $radio.closest('tr').addClass('table-active');
    }

    return {
        fmtDate: fmtDate,
        fmtInputDate: fmtInputDate,
        fmtMoney: fmtMoney,
        fmtNumericValue: fmtNumericValue,
        fmtQtyUnit: fmtQtyUnit,
        groupByServiceType: groupByServiceType,
        esc: esc,
        applyQuickRange: applyQuickRange,
        initFilterControls: initFilterControls,
        loadDropdown: loadDropdown,
        setButtonSaving: setButtonSaving,
        bindRowClickSelect: bindRowClickSelect,
        highlightSelectedRow: highlightSelectedRow
    };
})();
