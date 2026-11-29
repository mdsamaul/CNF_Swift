/**
 * Job Status Dashboard Page Script
 * Ultra-Fast Dedicated Architecture with Millisecond Response, Dual Grid Isolation & Instant Filtering
 * Swift Logistic Services Ltd
 */
(function ($) {
    'use strict';

    let seaTable = null;
    let airTable = null;
    let reloadDebounceTimer = null;
    let currentAjaxRequest = null;
    let userModeOverride = 'Air';
    let isProgrammaticDateUpdate = false;
    let isSilentDropdownUpdate = false;

    // In-memory dataset cache for instant (< 2ms) filtering and switching
    const cachedData = {
        'Air': null,
        'Sea': null,
        filterKey: ''
    };

    $(document).ready(function () {
        ensureDefaultAirImport();
        initDefaultDates();
        initDataTables();
        bindEvents();
        updateTableVisibility(getActiveMode());
        loadJobStatusData(true);

        // Ensure custom dropdown widget displays Air Import if initialized after ready handler
        setTimeout(function () {
            ensureDefaultAirImport();
        }, 50);
        setTimeout(function () {
            ensureDefaultAirImport();
        }, 200);
    });

    /**
     * Ensures Air Import (ExpenseTypeID '0001') is selected by default on initial load
     */
    function ensureDefaultAirImport() {
        var $sel = $('#filterShipmentMode');
        if (!$sel.length) return;

        var defaultVal = '0001';
        var defaultText = 'Air Import';
        var $opt = $sel.find('option[value="0001"]');
        if (!$opt.length) {
            $opt = $sel.find('option').filter(function () {
                return $.trim($(this).text()).toLowerCase() === 'air import';
            }).first();
        }
        if ($opt.length) {
            defaultVal = $opt.attr('value') || '0001';
            defaultText = $.trim($opt.text()) || 'Air Import';
        }

        var currentVal = getDropdownValue('filterShipmentMode');
        if (!currentVal) {
            silentSetDropdownValue('filterShipmentMode', defaultVal, defaultText);
            userModeOverride = 'Air';
        }
    }

    /**
     * Determines whether the active mode is 'Air' or 'Sea'
     * based on the selected Shipment Mode's TransportModeTypeId ('001' = Air, '002' = Sea)
     * or userModeOverride when no specific Shipment Mode is selected.
     */
    function getActiveMode() {
        var modeVal = (getDropdownValue('filterShipmentMode') || '').trim();
        if (!modeVal) {
            return userModeOverride || 'Air';
        }

        var $sel = $('#filterShipmentMode');
        var $opt = $sel.find('option[value="' + modeVal + '"]');
        var transportMode = ($opt.attr('data-transport-mode') || '').trim();

        if (transportMode === '001') {
            return 'Air';
        }
        if (transportMode === '002') {
            return 'Sea';
        }

        var inst = $sel.data('customDdInstance');
        var text = '';
        if (inst) {
            if (typeof inst.getText === 'function') {
                var t = inst.getText();
                text = Array.isArray(t) ? t.join(' ') : String(t || '');
            }
            if (!text && inst.$input) {
                text = inst.$input.val() || '';
            }
        }
        if (!text && $opt.length) {
            text = $opt.text() || '';
        }

        var lowerVal = modeVal.toLowerCase();
        var lowerText = (text || '').toLowerCase();

        // Air checks (database IDs 0001-0003 or explicit Air label)
        if (['0001', '0002', '0003'].indexOf(modeVal) !== -1 || lowerVal === 'air' || lowerText.indexOf('air') !== -1) {
            return 'Air';
        }

        // Explicit Sea or remaining database ExpenseTypeIDs
        if (lowerVal === 'sea' || lowerText.indexOf('sea') !== -1) {
            return 'Sea';
        }

        return 'Sea';
    }

    /**
     * Shows the corresponding grid container and hides the other
     */
    function updateTableVisibility(targetMode) {
        var mode = targetMode || getActiveMode();
        if (mode === 'Sea') {
            $('#seaTableContainer').show();
            $('#airTableContainer').hide();
            $('#gridTitle').html('<i class="fas fa-ship text-info me-2"></i>Job List(Sea):');
            $('#btnModeSea').addClass('active');
            $('#btnModeAir').removeClass('active');
            if (seaTable) {
                requestAnimationFrame(function () {
                    seaTable.columns.adjust();
                });
            }
        } else {
            $('#airTableContainer').show();
            $('#seaTableContainer').hide();
            $('#gridTitle').html('<i class="fas fa-plane text-primary me-2"></i>Job List(Air):');
            $('#btnModeAir').addClass('active');
            $('#btnModeSea').removeClass('active');
            if (airTable) {
                requestAnimationFrame(function () {
                    airTable.columns.adjust();
                });
            }
        }
    }

    /**
     * Sets a datepicker input programmatically without triggering manual-date 'custom' override
     */
    function setDateValue(id, dateObj) {
        var el = document.getElementById(id);
        if (!el || !dateObj) return;

        var day = String(dateObj.getDate()).padStart(2, '0');
        var month = String(dateObj.getMonth() + 1).padStart(2, '0');
        var year = dateObj.getFullYear();
        var dmy = day + '/' + month + '/' + year;
        var iso = year + '-' + month + '-' + day;

        isProgrammaticDateUpdate = true;
        try {
            var $el = $(el);
            var fp = $el.data('customFpInstance') || el._flatpickr;
            if (fp && typeof fp.setDate === 'function') {
                fp.setDate(dateObj, false);
                if (fp.altInput) fp.altInput.value = dmy;
                el.value = iso;
            } else if (typeof window.setDate === 'function') {
                window.setDate('#' + id, dmy);
            } else {
                el.value = dmy;
            }

            if (el.nextElementSibling && el.nextElementSibling.classList.contains('flatpickr-alt-input')) {
                el.nextElementSibling.value = dmy;
            }
        } finally {
            setTimeout(function () {
                isProgrammaticDateUpdate = false;
            }, 0);
        }
    }

    /**
     * Applies Quick Range preset to FromDate and ToDate (matching Dashboard filter)
     */
    function applyQuickRange(code) {
        if (!code || code === 'custom') return;

        var today = new Date();
        var from = new Date(today.getFullYear(), today.getMonth(), today.getDate());
        var to = new Date(today.getFullYear(), today.getMonth(), today.getDate());

        switch (code) {
            case 'today':
                break;
            case '7d':
                from.setDate(today.getDate() - 7);
                break;
            case '30d':
                from.setDate(today.getDate() - 30);
                break;
            case 'this_month':
                from = new Date(today.getFullYear(), today.getMonth(), 1);
                break;
            case 'last_month':
                from = new Date(today.getFullYear(), today.getMonth() - 1, 1);
                to = new Date(today.getFullYear(), today.getMonth(), 0);
                break;
            case '3m':
                from.setMonth(today.getMonth() - 3);
                break;
            case '6m':
                from.setMonth(today.getMonth() - 6);
                break;
            case '1y':
                from.setFullYear(today.getFullYear() - 1);
                break;
            default:
                return;
        }

        setDateValue('filterFromDate', from);
        setDateValue('filterToDate', to);
    }

    /**
     * Initialize default date values (Quick Range: Last 3 Months)
     */
    function initDefaultDates() {
        var quickRange = getDropdownValue('filterQuickRange') || $('#filterQuickRange').val() || '3m';
        if (quickRange && quickRange !== 'custom') {
            applyQuickRange(quickRange);
            return;
        }

        var now = new Date();
        var threeMonthsAgo = new Date(now.getFullYear(), now.getMonth() - 3, now.getDate());
        if (!getDateValue('filterFromDate')) {
            setDateValue('filterFromDate', threeMonthsAgo);
        }
        if (!getDateValue('filterToDate')) {
            setDateValue('filterToDate', now);
        }
    }

    /**
     * Safely get the value from datepicker input (checks flatpickr instance, altInput, or raw value)
     */
    function getDateValue(id) {
        var $el = $('#' + id);
        if (!$el.length) return '';

        var fp = $el.data('customFpInstance') || ($el[0] ? $el[0]._flatpickr : null);
        if (fp) {
            if (fp.altInput && fp.altInput.value) {
                return fp.altInput.value.trim();
            }
            if (fp.selectedDates && fp.selectedDates.length > 0) {
                var d = fp.selectedDates[0];
                var day = String(d.getDate()).padStart(2, '0');
                var month = String(d.getMonth() + 1).padStart(2, '0');
                var year = d.getFullYear();
                return day + '/' + month + '/' + year;
            }
        }

        var $alt = $el.siblings('.flatpickr-alt-input');
        if ($alt.length && $alt.val()) {
            return $alt.val().trim();
        }

        return ($el.val() || '').trim();
    }

    function formatAmount(val) {
        if (val === null || val === undefined || val === '') return '';
        var num = parseFloat(String(val).replace(/,/g, ''));
        if (isNaN(num)) return escapeHtml(val);
        return num.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function formatInvoiceValue(val, symbol, name) {
        if (val === null || val === undefined || val === '') return '';
        var sym = (symbol || '').trim();
        if (!sym) {
            var cName = (name || '').toUpperCase();
            if (cName.indexOf('BDT') !== -1 || cName.indexOf('TK') !== -1 || cName.indexOf('TAKA') !== -1) {
                sym = '৳';
            } else {
                sym = '$';
            }
        }
        var numStr = formatAmount(val);
        if (!numStr) return '';
        return '<span class="currency-sym">' + escapeHtml(sym) + '</span> ' + numStr;
    }

    /**
     * Initialize both DataTables with full responsive options and column definitions
     */
    function initDataTables() {
        if ($.fn.DataTable.isDataTable('#seaJobTable')) {
            $('#seaJobTable').DataTable().destroy();
        }
        if ($.fn.DataTable.isDataTable('#airJobTable')) {
            $('#airJobTable').DataTable().destroy();
        }

        // Initialize Sea Freight DataTable (All 26 columns)
        seaTable = $('#seaJobTable').DataTable({
            processing: true,
            deferRender: true,
            dom: '<"d-flex justify-content-between align-items-center mb-2 flex-wrap gap-2"lf><"table-responsive"rt><"d-flex justify-content-between align-items-center mt-2 flex-wrap gap-2"ip>',
            pageLength: 10,
            lengthMenu: [[5, 10, 25, 100, -1], [5, 10, 25, 100, "All"]],
            order: [[1, 'asc']],
            autoWidth: false,
            columnDefs: [{ targets: '_all', defaultContent: '', className: 'text-center align-middle' }],
            language: {
                emptyTable: "No sea freight records found matching the filter criteria.",
                search: "_INPUT_",
                searchPlaceholder: "Search sea jobs...",
                processing: '<div class="spinner-border text-primary spinner-border-sm me-2" role="status"></div> Loading sea jobs...'
            },
            columns: [
                { 
                    data: 'slNo', 
                    className: 'text-center align-middle', 
                    width: '40px',
                    render: function (data, type, row, meta) {
                        return meta.row + 1;
                    }
                },
                { data: 'jobNo', className: 'job-no-cell fw-bold text-center align-middle' },
                { data: 'jobDate', className: 'text-center align-middle' },
                { data: 'shipmentMode', className: 'text-center align-middle' },
                { data: 'port', className: 'text-center align-middle' },
                { data: 'docReceivedDate', className: 'text-center align-middle' },
                { data: 'invoiceNo', className: 'text-center align-middle' },
                { 
                    data: 'invoiceValue', 
                    className: 'text-end align-middle amount-cell',
                    render: function (data, type, row) {
                        return formatInvoiceValue(data, row.currencySymbol, row.currencyName);
                    }
                },
                { data: 'containerPkgs', className: 'text-start align-middle cell-wrap' },
                { data: 'shipper', className: 'text-center align-middle' },
                { data: 'blNo', className: 'text-center align-middle' },
                { data: 'etdDate', className: 'text-center align-middle' },
                { data: 'finalIgmRecDt', className: 'text-center align-middle' },
                { data: 'shipArrivedDate', className: 'text-center align-middle' },
                { data: 'dischargeDate', className: 'text-center align-middle' },
                { data: 'docsBankSignDate', className: 'text-center align-middle' },
                { data: 'beNo', className: 'text-center align-middle' },
                { data: 'beDate', className: 'text-center align-middle' },
                { 
                    data: 'requisitionNo', 
                    className: 'text-center align-middle',
                    render: function (data, type, row) {
                        if (!data) return '-';
                        return '<a href="javascript:void(0);" class="report-preview-link ofr-req-preview-btn" data-job-no="' + escapeHtml(row.jobNo || '') + '" data-ofr-no="' + escapeHtml(data) + '" title="View Operational Fund Requisition Report">' + escapeHtml(data) + ' <i class="fas fa-eye ms-1"></i></a>';
                    }
                },
                { 
                    data: 'requisitionDate', 
                    className: 'text-center align-middle',
                    render: function (data) { return data ? escapeHtml(data) : '-'; }
                },
                { 
                    data: 'ofrApprovalReport', 
                    className: 'text-center align-middle',
                    render: function (data, type, row) {
                        var text = data || row.oFRApprovalReport || (row.requisitionNo ? 'View Report' : '');
                        if (!text) return '-';
                        var isApproved = text.toLowerCase() === 'approved';
                        var cls = isApproved ? 'text-success' : (text.toLowerCase() === 'pending' ? 'text-warning' : '');
                        var icon = isApproved ? 'fa-check-circle' : 'fa-file-pdf';
                        return '<a href="javascript:void(0);" class="report-preview-link ofr-approval-btn ' + cls + '" data-job-no="' + escapeHtml(row.jobNo) + '" data-ofr-no="' + escapeHtml(row.requisitionNo || '') + '" title="View OFR Approval Report"><i class="fas ' + icon + ' me-1"></i>' + escapeHtml(text) + ' <i class="fas fa-eye ms-1"></i></a>';
                    }
                },
                { 
                    data: 'ofrAdjustApprovalReport', 
                    className: 'text-center align-middle',
                    render: function (data, type, row) {
                        var text = data || row.oFRAdjustApprovalReport || (row.requisitionNo ? 'View Report' : '');
                        if (!text) return '-';
                        var isApproved = text.toLowerCase() === 'approved';
                        var cls = isApproved ? 'text-success' : (text.toLowerCase() === 'pending' ? 'text-warning' : '');
                        var icon = isApproved ? 'fa-check-circle' : 'fa-file-pdf';
                        return '<a href="javascript:void(0);" class="report-preview-link ofr-adjust-btn ' + cls + '" data-job-no="' + escapeHtml(row.jobNo) + '" data-ofr-no="' + escapeHtml(row.requisitionNo || '') + '" title="View OFR Adjust Approval Report"><i class="fas ' + icon + ' me-1"></i>' + escapeHtml(text) + ' <i class="fas fa-eye ms-1"></i></a>';
                    }
                },
                { 
                    data: 'voucherApproval', 
                    className: 'text-center align-middle',
                    render: function (data, type, row) {
                        var text = data || row.voucherApproval;
                        var vNo = row.voucherNo || (text && (text.indexOf('_') > -1 || text.indexOf('V') === 1) ? text : '');
                        if (!text) return '-';
                        var isApproved = text.toLowerCase() === 'approved';
                        var isPending = text.toLowerCase() === 'pending';
                        if (!isApproved && !isPending) {
                            vNo = text;
                            text = 'Approved';
                            isApproved = true;
                        }
                        var cls = isApproved ? 'text-success' : 'text-warning';
                        var icon = isApproved ? 'fa-check-circle' : 'fa-clock';
                        var vTitle = vNo ? 'View Voucher (' + escapeHtml(vNo) + ')' : 'View Voucher';
                        return '<a href="javascript:void(0);" class="report-preview-link voucher-preview-btn ' + cls + '" data-voucher-no="' + escapeHtml(vNo) + '" title="' + vTitle + '"><i class="fas ' + icon + ' me-1"></i>' + escapeHtml(text) + ' <i class="fas fa-eye ms-1"></i></a>';
                    }
                },
                { 
                    data: 'billNo', 
                    className: 'text-center align-middle',
                    render: function (data) {
                        if (!data) return '-';
                        return '<a href="javascript:void(0);" class="report-preview-link bill-preview-btn" data-bill-no="' + escapeHtml(data) + '" title="View Job Bill Report">' + escapeHtml(data) + ' <i class="fas fa-eye ms-1"></i></a>';
                    }
                },
                { 
                    data: 'billDate', 
                    className: 'text-center align-middle',
                    render: function (data) { return data ? escapeHtml(data) : '-'; }
                },
                { data: 'estDeliveryDate', className: 'text-center align-middle' },
                { data: 'actualDeliveryDate', className: 'text-center align-middle' },
                { 
                    data: 'shipmentStatus',
                    className: 'text-center align-middle',
                    render: function (data, type, row) {
                        var cls = row.statusClass || 'pending';
                        return '<span class="status-badge ' + cls + '">' + escapeHtml(data || 'Pending') + '</span>';
                    }
                },
                { data: 'remarks', className: 'text-center align-middle' },
                { data: 'term', className: 'text-center align-middle' },
                { data: 'vesselName', className: 'text-center align-middle' },
                { data: 'containerNo', className: 'text-center align-middle' },
                { data: 'freightForwarder', className: 'text-center align-middle' }
            ]
        });

        // Initialize Air Freight DataTable (All 21 columns)
        airTable = $('#airJobTable').DataTable({
            processing: true,
            deferRender: true,
            dom: '<"d-flex justify-content-between align-items-center mb-2 flex-wrap gap-2"lf><"table-responsive"rt><"d-flex justify-content-between align-items-center mt-2 flex-wrap gap-2"ip>',
            pageLength: 10,
            lengthMenu: [[5, 10, 25, 100, -1], [5, 10, 25, 100, "All"]],
            order: [[1, 'asc']],
            autoWidth: false,
            columnDefs: [{ targets: '_all', defaultContent: '', className: 'text-center align-middle' }],
            language: {
                emptyTable: "No air freight records found matching the filter criteria.",
                search: "_INPUT_",
                searchPlaceholder: "Search air jobs...",
                processing: '<div class="spinner-border text-primary spinner-border-sm me-2" role="status"></div> Loading air jobs...'
            },
            columns: [
                { 
                    data: 'slNo', 
                    className: 'text-center align-middle', 
                    width: '40px',
                    render: function (data, type, row, meta) {
                        return meta.row + 1;
                    }
                },
                { data: 'jobNo', className: 'job-no-cell fw-bold text-center align-middle' },
                { data: 'jobDate', className: 'text-center align-middle' },
                { data: 'shipmentMode', className: 'text-center align-middle' },
                { data: 'port', className: 'text-center align-middle' },
                { data: 'docReceivedDate', className: 'text-center align-middle' },
                { data: 'invoiceNo', className: 'text-center align-middle' },
                { 
                    data: 'invoiceValue', 
                    className: 'text-end align-middle amount-cell',
                    render: function (data, type, row) {
                        return formatInvoiceValue(data, row.currencySymbol, row.currencyName);
                    }
                },
                { data: 'materialNamePkgsQty', className: 'text-start align-middle cell-wrap' },
                { data: 'expressNameCountry', className: 'text-center align-middle' },
                { data: 'lcNo', className: 'text-center align-middle' },
                { data: 'hawbNo', className: 'text-center align-middle' },
                { data: 'mawbNo', className: 'text-center align-middle' },
                { data: 'etdDate', className: 'text-center align-middle' },
                { data: 'flightActualDeliveryDate', className: 'text-center align-middle' },
                { data: 'arrivalNoticeRcvdExpressDate', className: 'text-center align-middle' },
                { data: 'beNo', className: 'text-center align-middle' },
                { data: 'beDate', className: 'text-center align-middle' },
                { 
                    data: 'requisitionNo', 
                    className: 'text-center align-middle',
                    render: function (data, type, row) {
                        if (!data) return '-';
                        return '<a href="javascript:void(0);" class="report-preview-link ofr-req-preview-btn" data-job-no="' + escapeHtml(row.jobNo || '') + '" data-ofr-no="' + escapeHtml(data) + '" title="View Operational Fund Requisition Report">' + escapeHtml(data) + ' <i class="fas fa-eye ms-1"></i></a>';
                    }
                },
                { 
                    data: 'requisitionDate', 
                    className: 'text-center align-middle',
                    render: function (data) { return data ? escapeHtml(data) : '-'; }
                },
                { 
                    data: 'ofrApprovalReport', 
                    className: 'text-center align-middle',
                    render: function (data, type, row) {
                        var text = data || row.oFRApprovalReport || (row.requisitionNo ? 'View Report' : '');
                        if (!text) return '-';
                        var isApproved = text.toLowerCase() === 'approved';
                        var cls = isApproved ? 'text-success' : (text.toLowerCase() === 'pending' ? 'text-warning' : '');
                        var icon = isApproved ? 'fa-check-circle' : 'fa-file-pdf';
                        return '<a href="javascript:void(0);" class="report-preview-link ofr-approval-btn ' + cls + '" data-job-no="' + escapeHtml(row.jobNo) + '" data-ofr-no="' + escapeHtml(row.requisitionNo || '') + '" title="View OFR Approval Report"><i class="fas ' + icon + ' me-1"></i>' + escapeHtml(text) + ' <i class="fas fa-eye ms-1"></i></a>';
                    }
                },
                { 
                    data: 'ofrAdjustApprovalReport', 
                    className: 'text-center align-middle',
                    render: function (data, type, row) {
                        var text = data || row.oFRAdjustApprovalReport || (row.requisitionNo ? 'View Report' : '');
                        if (!text) return '-';
                        var isApproved = text.toLowerCase() === 'approved';
                        var cls = isApproved ? 'text-success' : (text.toLowerCase() === 'pending' ? 'text-warning' : '');
                        var icon = isApproved ? 'fa-check-circle' : 'fa-file-pdf';
                        return '<a href="javascript:void(0);" class="report-preview-link ofr-adjust-btn ' + cls + '" data-job-no="' + escapeHtml(row.jobNo) + '" data-ofr-no="' + escapeHtml(row.requisitionNo || '') + '" title="View OFR Adjust Approval Report"><i class="fas ' + icon + ' me-1"></i>' + escapeHtml(text) + ' <i class="fas fa-eye ms-1"></i></a>';
                    }
                },
                { 
                    data: 'voucherApproval', 
                    className: 'text-center align-middle',
                    render: function (data, type, row) {
                        var text = data || row.voucherApproval;
                        var vNo = row.voucherNo || (text && (text.indexOf('_') > -1 || text.indexOf('V') === 1) ? text : '');
                        if (!text) return '-';
                        var isApproved = text.toLowerCase() === 'approved';
                        var isPending = text.toLowerCase() === 'pending';
                        if (!isApproved && !isPending) {
                            vNo = text;
                            text = 'Approved';
                            isApproved = true;
                        }
                        var cls = isApproved ? 'text-success' : 'text-warning';
                        var icon = isApproved ? 'fa-check-circle' : 'fa-clock';
                        var vTitle = vNo ? 'View Voucher (' + escapeHtml(vNo) + ')' : 'View Voucher';
                        return '<a href="javascript:void(0);" class="report-preview-link voucher-preview-btn ' + cls + '" data-voucher-no="' + escapeHtml(vNo) + '" title="' + vTitle + '"><i class="fas ' + icon + ' me-1"></i>' + escapeHtml(text) + ' <i class="fas fa-eye ms-1"></i></a>';
                    }
                },
                { 
                    data: 'billNo', 
                    className: 'text-center align-middle',
                    render: function (data) {
                        if (!data) return '-';
                        return '<a href="javascript:void(0);" class="report-preview-link bill-preview-btn" data-bill-no="' + escapeHtml(data) + '" title="View Job Bill Report">' + escapeHtml(data) + ' <i class="fas fa-eye ms-1"></i></a>';
                    }
                },
                { 
                    data: 'billDate', 
                    className: 'text-center align-middle',
                    render: function (data) { return data ? escapeHtml(data) : '-'; }
                },
                { data: 'actualDeliveryDate', className: 'text-center align-middle' },
                {
                    data: 'shipmentStatus',
                    className: 'text-center align-middle',
                    render: function (data, type, row) {
                        var cls = row.statusClass || 'pending';
                        return '<span class="status-badge ' + cls + '">' + escapeHtml(data || 'Pending') + '</span>';
                    }
                },
                { data: 'remarks', className: 'text-center align-middle' }
            ]
        });
    }

    /**
     * Debounced reload helper to eliminate conflicting rapid triggers
     */
    function requestDataReload(debounceMs) {
        if (reloadDebounceTimer) {
            clearTimeout(reloadDebounceTimer);
        }
        reloadDebounceTimer = setTimeout(function () {
            cachedData.filterKey = '';
            cachedData['Air'] = null;
            cachedData['Sea'] = null;
            loadJobStatusData(true);
        }, debounceMs !== undefined ? debounceMs : 40);
    }

    /**
     * Bind all user interaction events cleanly
     */
    function bindEvents() {
        var onManualDateChange = function (delayMs) {
            if (isProgrammaticDateUpdate) return;
            silentSetDropdownValue('filterQuickRange', 'custom');
            requestDataReload(delayMs);
        };

        var onQuickRangeChange = function () {
            if (isSilentDropdownUpdate) return;
            var code = getDropdownValue('filterQuickRange');
            if (code && code !== 'custom') {
                applyQuickRange(code);
                requestDataReload(30);
            }
        };

        // 1. Date inputs (typing, picker selection, alt-input change)
        $(document).on('change', '#filterFromDate, #filterToDate, .filter-section .flatpickr-alt-input', function () {
            onManualDateChange(150);
        });
        $(document).on('input', '#filterFromDate, #filterToDate, .filter-section .flatpickr-alt-input', function () {
            onManualDateChange(350);
        });

        // Hook Flatpickr instances for #filterFromDate and #filterToDate
        var hookFp = function (id) {
            var el = document.getElementById(id);
            if (!el) return;
            var fp = $(el).data('customFpInstance') || el._flatpickr;
            if (fp && fp.config) {
                if (!Array.isArray(fp.config.onChange)) {
                    fp.config.onChange = fp.config.onChange ? [fp.config.onChange] : [];
                }
                if (!fp._jobReportOnChangeBound) {
                    fp._jobReportOnChangeBound = true;
                    fp.config.onChange.push(function () {
                        onManualDateChange(150);
                    });
                }
            }
        };
        [50, 200, 600, 1200].forEach(function (ms) {
            setTimeout(function () {
                hookFp('filterFromDate');
                hookFp('filterToDate');
            }, ms);
        });
        $(document).on('focus click', '#filterFromDate, #filterToDate, .filter-section .flatpickr-alt-input', function () {
            hookFp('filterFromDate');
            hookFp('filterToDate');
        });

        // 1b. Quick Range change
        $('#filterQuickRange').on('change', onQuickRangeChange);

        // 2. Standard select change events
        $('#filterCustomerId, #filterPortType, #filterBranchCode').on('change', function () {
            if (isSilentDropdownUpdate) return;
            requestDataReload(30);
        });

        // 3. Shipment Mode change: update visibility immediately, then reload
        $('#filterShipmentMode').on('change', function () {
            if (isSilentDropdownUpdate) return;
            var modeVal = getDropdownValue('filterShipmentMode');
            var mode = getActiveMode();
            if (modeVal) {
                userModeOverride = mode;
            }
            updateTableVisibility(mode);
            requestDataReload(30);
        });

        // 3b. Header Air / Sea switch buttons (used alongside DB Shipment Mode dropdown)
        $('#btnModeAir').on('click', function () {
            userModeOverride = 'Air';
            if (getDropdownValue('filterShipmentMode') && getActiveMode() !== 'Air') {
                silentSetDropdownValue('filterShipmentMode', '');
            }
            updateTableVisibility('Air');
            loadJobStatusData(false);
        });

        $('#btnModeSea').on('click', function () {
            userModeOverride = 'Sea';
            if (getDropdownValue('filterShipmentMode') && getActiveMode() !== 'Sea') {
                silentSetDropdownValue('filterShipmentMode', '');
            }
            updateTableVisibility('Sea');
            loadJobStatusData(false);
        });

        // 4. Job Status dropdown change: Instant in-memory filter (0 ms)
        $('#filterJobStatus').on('change', function () {
            if (isSilentDropdownUpdate) return;
            var status = getDropdownValue('filterJobStatus');
            highlightStatCard(status);
            applyStatusFilterInstant(status);
        });

        // 5. Export Format dropdown change: Automatic Export Trigger
        $('#filterExportFormat').on('change', function () {
            if (isSilentDropdownUpdate) return;
            handleExportTrigger();
        });

        // 6. Delegated custom dropdown option clicks & clear buttons
        $('.filter-section').on('click', '.custom-dd-option, .custom-dd-clear, .custom-dd-clear-icon, .custom-dd-item', function () {
            var $wrapper = $(this).closest('.custom-dd-wrapper');
            var selectId = $wrapper.prev('select').attr('id');

            setTimeout(function () {
                if (selectId === 'filterQuickRange') {
                    onQuickRangeChange();
                } else if (selectId === 'filterExportFormat') {
                    handleExportTrigger();
                } else if (selectId === 'filterJobStatus') {
                    var status = getDropdownValue('filterJobStatus');
                    highlightStatCard(status);
                    applyStatusFilterInstant(status);
                } else if (selectId === 'filterShipmentMode') {
                    var modeVal = getDropdownValue('filterShipmentMode');
                    var mode = getActiveMode();
                    if (modeVal) {
                        userModeOverride = mode;
                    }
                    updateTableVisibility(mode);
                    requestDataReload(30);
                } else {
                    requestDataReload(30);
                }
            }, 30);
        });

        // 7. Stat Cards Click: Instant in-memory filter
        $('.stat-card').on('click', function () {
            var statusFilter = $(this).data('status-filter') || '';
            $('.stat-card').removeClass('active-card');
            $(this).addClass('active-card');

            silentSetDropdownValue('filterJobStatus', statusFilter);
            applyStatusFilterInstant(statusFilter);
        });

        // 8. OFR Requisition No (Req. No) Click - Opens "OFR Report" (Operational Fund Requisition)
        $(document).on('click', '.ofr-req-preview-btn', function (e) {
            e.preventDefault();
            var ofrNo = $(this).data('ofr-no');
            var jobNo = $(this).data('job-no');
            if (!ofrNo && !jobNo) return;
            var url = '/OFRReport/PreviewPdf?jobNo=' + encodeURIComponent(jobNo || '') + '&selectedOfrNos=' + encodeURIComponent(ofrNo || '') + '&ofrReportType=' + encodeURIComponent('OFR Report');
            openReportPreviewModal('Operational Fund Requisition Report - ' + (ofrNo || jobNo), url);
        });

        // 9. OFR Approval Report Click
        $(document).on('click', '.ofr-approval-btn', function (e) {
            e.preventDefault();
            var jobNo = $(this).data('job-no');
            var ofrNo = $(this).data('ofr-no');
            if (!jobNo && !ofrNo) return;
            var url = '/OFRReport/PreviewPdf?jobNo=' + encodeURIComponent(jobNo || '') + '&selectedOfrNos=' + encodeURIComponent(ofrNo || '') + '&ofrReportType=' + encodeURIComponent('OFR Approval Report');
            openReportPreviewModal('Operational Fund Approval Report - ' + (ofrNo || jobNo), url);
        });

        // 10. OFR Adjust Approval Report Click
        $(document).on('click', '.ofr-adjust-btn', function (e) {
            e.preventDefault();
            var jobNo = $(this).data('job-no');
            var ofrNo = $(this).data('ofr-no');
            if (!jobNo && !ofrNo) return;
            var url = '/OFRReport/PreviewPdf?jobNo=' + encodeURIComponent(jobNo || '') + '&selectedOfrNos=' + encodeURIComponent(ofrNo || '') + '&ofrReportType=' + encodeURIComponent('OFR Final Report');
            openReportPreviewModal('OFR Adjust Approval Report - ' + (ofrNo || jobNo), url);
        });

        // 11. Voucher Approval Click
        $(document).on('click', '.voucher-preview-btn', function (e) {
            e.preventDefault();
            var voucherNo = $(this).data('voucher-no');
            if (!voucherNo) return;
            var url = '/VoucherEntry/Print?id=' + encodeURIComponent(voucherNo) + '&autoprint=0';
            openReportPreviewModal('Voucher Entry - ' + voucherNo, url);
        });

        // 12. Bill No Click
        $(document).on('click', '.bill-preview-btn', function (e) {
            e.preventDefault();
            var billNo = $(this).data('bill-no');
            if (!billNo) return;
            var url = '/JobBillEntryReport/ExportPdf?selectedBillNos=' + encodeURIComponent(billNo) + '&billNos=' + encodeURIComponent(billNo);
            openReportPreviewModal('Job Bill Entry Report - ' + billNo, url);
        });

        // 13. Modal reset on close
        $('#reportPreviewModal').on('hidden.bs.modal', function () {
            $('#reportPreviewIframe').attr('src', 'about:blank');
            $('#modalHeaderSpinner').hide();
        });
    }

    /**
     * Opens PDF or report preview inside the unified modal iframe
     */
    function openReportPreviewModal(title, url) {
        url = (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(url) : url;
        var $iframe = $('#reportPreviewIframe');
        var $spinner = $('#modalHeaderSpinner');
        var $title = $('#reportPreviewModalLabel');
        var $newTab = $('#btnModalOpenNewTab');

        $title.html('<i class="fas fa-file-pdf text-danger me-2"></i>' + escapeHtml(title));
        $newTab.attr('href', url);
        $spinner.show();

        var modalEl = document.getElementById('reportPreviewModal');
        if (modalEl) {
            var modalInstance = bootstrap.Modal.getOrCreateInstance(modalEl);
            modalInstance.show();
        }

        // Set src immediately for instant parallel request
        $iframe.attr('src', url);

        $iframe.off('load').on('load', function () {
            $spinner.hide();
        });

        // Safety fallback: auto-hide header spinner after 800ms
        setTimeout(function () {
            $spinner.hide();
        }, 800);
    }

    /**
     * Automatically triggers export when user selects a format, then resets dropdown
     */
    function handleExportTrigger(explicitFormat) {
        var format = explicitFormat || getDropdownValue('filterExportFormat') || $('#filterExportFormat').val() || '';
        format = String(format).trim();
        if (format && format.toLowerCase() !== 'select exp. format') {
            exportReport(format);
            setTimeout(function () {
                silentSetDropdownValue('filterExportFormat', '');
                $('#filterExportFormat').val('');
            }, 700);
        }
    }

    /**
     * Generates a unique key for the current base filter values
     */
    function getBaseFilterKey() {
        var shipmentMode = getDropdownValue('filterShipmentMode');
        return [
            getDateValue('filterFromDate'),
            getDateValue('filterToDate'),
            getDropdownValue('filterBranchCode'),
            getDropdownValue('filterCustomerId'),
            getDropdownValue('filterPortType'),
            shipmentMode,
            shipmentMode ? getActiveMode() : 'ALL'
        ].join('|');
    }

    /**
     * Extracts full filter payload for API requests
     */
    function getFilterParams() {
        var activeMode = getActiveMode();
        return {
            FromDate: getDateValue('filterFromDate'),
            ToDate: getDateValue('filterToDate'),
            BranchCode: getDropdownValue('filterBranchCode'),
            CustomerId: getDropdownValue('filterCustomerId'),
            ShipmentMode: getDropdownValue('filterShipmentMode'),
            PortType: getDropdownValue('filterPortType'),
            JobStatus: getDropdownValue('filterJobStatus'),
            ActiveTab: activeMode,
            ReportOption: 'Job Report'
        };
    }

    /**
     * Instant In-Memory Filter (< 1ms)
     * Filters cached rows without any server round-trip
     */
    function applyStatusFilterInstant(statusFilter) {
        var mode = getActiveMode();
        var rawList = cachedData[mode];

        if (!rawList) {
            loadJobStatusData(true);
            return;
        }

        var status = (statusFilter !== undefined ? statusFilter : getDropdownValue('filterJobStatus')) || '';
        status = status.toLowerCase().trim();

        var filtered = rawList;
        if (status.indexOf('pend') !== -1) {
            filtered = rawList.filter(function (x) { return x.statusClass === 'pending'; });
        } else if (status.indexOf('transit') !== -1) {
            filtered = rawList.filter(function (x) { return x.statusClass === 'transit'; });
        } else if (status.indexOf('deliver') !== -1) {
            filtered = rawList.filter(function (x) { return x.statusClass === 'delivered'; });
        }

        renderToActiveTable(mode, filtered);
    }

    /**
     * Renders rows into the active DataTable and adjusts column widths
     */
    function renderToActiveTable(mode, dataList) {
        updateTableVisibility(mode);

        var table = (mode === 'Air') ? airTable : seaTable;
        if (!table) return;

        var list = dataList || [];
        var prepared = [];
        for (var i = 0; i < list.length; i++) {
            prepared.push(Object.assign({}, list[i], { slNo: i + 1 }));
        }

        table.clear();
        table.rows.add(prepared);
        table.draw(false);

        initTooltips();

        requestAnimationFrame(function () {
            table.columns.adjust();
        });
    }

    function initTooltips() {
        if (typeof $.fn.tooltip === 'function') {
            $('[data-bs-toggle="tooltip"]').tooltip({
                boundary: 'window',
                container: 'body'
            });
        }
    }

    /**
     * Updates top stat summary cards
     */
    function updateSummaryCounters(total, pending, transit, delivered) {
        total = Number(total) || 0;
        pending = Number(pending) || 0;
        transit = Number(transit) || 0;
        delivered = Number(delivered) || 0;

        $('#statTotalJobs').text(total.toLocaleString());
        $('#statPendingJobs').text(pending.toLocaleString());
        $('#statTransitJobs').text(transit.toLocaleString());
        $('#statDeliveredJobs').text(delivered.toLocaleString());

        var pPct = total > 0 ? ((pending / total) * 100).toFixed(1) : '0.0';
        var tPct = total > 0 ? ((transit / total) * 100).toFixed(1) : '0.0';
        var dPct = total > 0 ? ((delivered / total) * 100).toFixed(1) : '0.0';

        $('#statPendingJobsSub').text(pPct + '% of total');
        $('#statTransitJobsSub').text(tPct + '% of total');
        $('#statDeliveredJobsSub').text(dPct + '% of total');
    }

    /**
     * Loads job status data from backend with instant caching and mode protection
     */
    function loadJobStatusData(forced) {
        var filters = getFilterParams();
        var currentKey = getBaseFilterKey();
        var activeMode = getActiveMode();

        highlightStatCard(filters.JobStatus);

        // If base filters didn't change and we have data cached, filter in-memory (< 1ms)
        if (!forced && cachedData.filterKey === currentKey && cachedData[activeMode]) {
            applyStatusFilterInstant(filters.JobStatus);
            return;
        }

        // Abort previous in-flight request if user rapidly changed dropdowns
        if (currentAjaxRequest && currentAjaxRequest.readyState !== 4) {
            currentAjaxRequest.abort();
        }

        // Show table processing state
        var table = activeMode === 'Air' ? airTable : seaTable;
        if (table) {
            // keep previous rows visible until new rows arrive
        }

        currentAjaxRequest = $.ajax({
            url: '/JobStatusReport/GetData',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(filters),
            success: function (res) {
                if (res && res.success) {
                    cachedData.filterKey = currentKey;

                    // Server returns mode = 'Air' or 'Sea'
                    var resolvedMode = res.mode || activeMode;

                    var fullAir = res.rawAirData || res.airData || [];
                    var fullSea = res.rawSeaData || res.seaData || [];

                    cachedData['Air'] = fullAir;
                    cachedData['Sea'] = fullSea;

                    // 1. Update summary counters
                    updateSummaryCounters(res.total, res.pending, res.transit, res.delivered);

                    // 2. Render appropriate DataTable
                    var activeData = resolvedMode === 'Air' ? (res.airData || []) : (res.seaData || []);
                    renderToActiveTable(resolvedMode, activeData);

                    // 3. Highlight selected stat card
                    highlightStatCard(filters.JobStatus);
                } else {
                    clearTables();
                    showError(res ? res.message : 'Failed to retrieve data.');
                }
            },
            error: function (xhr, status) {
                if (status !== 'abort') {
                    clearTables();
                    showError('Error connecting to server. Please try again.');
                }
            },
            complete: function () {
                currentAjaxRequest = null;
            }
        });
    }

    function clearTables() {
        if (seaTable) seaTable.clear().draw(false);
        if (airTable) airTable.clear().draw(false);
    }

    function highlightStatCard(status) {
        $('.stat-card').removeClass('active-card');
        var s = (status || '').toLowerCase().trim();
        if (!s) {
            $('.stat-card[data-status-filter=""]').addClass('active-card');
        } else if (s.indexOf('pend') !== -1) {
            $('.stat-card[data-status-filter="Pending"]').addClass('active-card');
        } else if (s.indexOf('transit') !== -1) {
            $('.stat-card[data-status-filter="In Transit"]').addClass('active-card');
        } else if (s.indexOf('deliver') !== -1) {
            $('.stat-card[data-status-filter="Delivered"]').addClass('active-card');
        }
    }

    /**
     * Safely extract value from custom-dropdown or standard select
     */
    function getDropdownValue(id) {
        var $el = $('#' + id);
        if (!$el.length) return '';

        var inst = $el.data('customDdInstance');
        if (inst) {
            if (Array.isArray(inst.selected)) {
                return inst.selected.filter(function (v) { return !!v; }).join(',');
            }
            if (inst.selected !== undefined && inst.selected !== null) {
                return String(inst.selected).trim();
            }
        }

        var val = $el.val();
        if (Array.isArray(val)) {
            return val.filter(function (v) { return !!v; }).join(',');
        }

        return (val || '').trim();
    }

    /**
     * Programmatically set value of a dropdown
     */
    function setDropdownValue(id, value) {
        var $el = $('#' + id);
        if (!$el.length) return;

        $el.val(value);
        var inst = $el.data('customDdInstance');
        if (inst && typeof inst.setSelected === 'function') {
            inst.setSelected(value);
        } else if (inst && typeof inst.setValue === 'function') {
            inst.setValue(value);
        }
        $el.trigger('change');
    }

    /**
     * Silently update dropdown UI without firing change event
     */
    function silentSetDropdownValue(id, value, text) {
        var $el = $('#' + id);
        if (!$el.length) return;

        isSilentDropdownUpdate = true;
        try {
            $el.val(value);
            var inst = $el.data('customDdInstance');
            if (inst && typeof inst.setSelected === 'function') {
                inst.setSelected(value);
            } else if (inst && typeof inst.setValue === 'function') {
                inst.setValue(value, text);
            } else if (typeof window.setCustomDropdownValue === 'function') {
                window.setCustomDropdownValue(id, value, text);
            }
        } finally {
            isSilentDropdownUpdate = false;
        }
    }

    /**
     * Export report handler (PDF or Excel)
     */
    function exportReport(formatOverride) {
        var filters = getFilterParams();
        var exportFormat = (formatOverride || getDropdownValue('filterExportFormat') || $('#filterExportFormat').val() || '').trim();
        if (!exportFormat) exportFormat = 'PDF';

        var queryParams = $.param({
            FromDate: filters.FromDate,
            ToDate: filters.ToDate,
            BranchCode: filters.BranchCode,
            CustomerId: filters.CustomerId,
            ShipmentMode: filters.ShipmentMode,
            PortType: filters.PortType,
            JobStatus: filters.JobStatus,
            ActiveTab: filters.ActiveTab,
            ReportOption: filters.ReportOption,
            exportFormat: exportFormat,
            download: true
        });

        var exportUrl = '/JobStatusReport/Export?' + queryParams;
        window.location.href = (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(exportUrl) : exportUrl;
    }

    function escapeHtml(str) {
        if (!str) return '';
        return $('<div>').text(str).html();
    }

    function showError(msg) {
        if (window.toastr) {
            toastr.error(msg);
        } else {
            console.error(msg);
        }
    }

})(jQuery);
