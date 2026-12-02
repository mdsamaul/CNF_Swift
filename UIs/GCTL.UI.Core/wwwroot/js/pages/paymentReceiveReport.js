(function ($) {
    'use strict';

    // Global Renderers
    window.gctlRenderers = window.gctlRenderers || {};

    window.gctlRenderers.formatCurrency = function (data, type) {
        if (data === null || data === undefined || data === '' || isNaN(data)) {
            return (type === 'sort' || type === 'type') ? 0 : '0.00';
        }
        var num = parseFloat(data);
        if (type === 'sort' || type === 'type') {
            return num;
        }
        if (Math.abs(num) < 0.00001) {
            return '0.00';
        }
        return num.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    };

    function escapeHtml(str) {
        if (str === null || str === undefined) return '';
        return String(str)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    // Status badge renderer
    window.gctlRenderers.renderPaymentStatus = function (data, type) {
        var status = (data || 'Pending').toString().trim();
        if (type !== 'display') return status;
        var isApproved = status.toLowerCase() === 'approved';
        var cls = isApproved ? 'pr-status-approved' : 'pr-status-pending';
        return '<span class="pr-status-badge ' + cls + '">' + escapeHtml(status) + '</span>';
    };

    // Invoice list renderer: if > 1 invoice, show first + hover badge with list
    window.gctlRenderers.renderInvoiceList = function (data, type, row) {
        if (!data || typeof data !== 'string') return '';
        if (type !== 'display') return data;

        var rawList = data.split(',').map(function (s) { return s.trim(); }).filter(Boolean);
        if (rawList.length <= 1) {
            return escapeHtml(rawList[0] || '');
        }

        var firstInv = escapeHtml(rawList[0]);
        var remainingCount = rawList.length - 1;
        var popoverHtml = '<ul class="invoice-popover-list">' +
            rawList.map(function (inv) { return '<li><i class="fas fa-file-invoice text-primary me-1"></i>' + escapeHtml(inv) + '</li>'; }).join('') +
            '</ul>';

        var encodedHtml = encodeURIComponent(popoverHtml);

        return '<span class="text-nowrap">' + firstInv +
            ' <span class="inv-more-badge" role="button" tabindex="0" data-bs-html="true" data-bs-title="All Invoices (' + rawList.length + ')" data-bs-content-html="' + encodedHtml + '">+' + remainingCount + ' More</span>' +
            '</span>';
    };

    let gridTable = null;
    let filterDebounceTimer = null;
    let isInitialized = false;
    let isProgrammaticDateUpdate = false;
    let isSilentDropdownUpdate = false;

    $(document).ready(function () {
        if ($.fn.dataTable && $.fn.dataTable.ext) {
            $.fn.dataTable.ext.errMode = 'none';
        }

        initDefaultDates();
        initGrid();
        bindEvents();

        setTimeout(function () {
            isInitialized = true;
        }, 500);
    });

    function silentSetDropdownValue(id, value) {
        var el = document.getElementById(id);
        if (!el) return;
        isSilentDropdownUpdate = true;
        try {
            var $el = $(el);
            $el.val(value);
            var label = $el.find('option[value="' + value + '"]').text() || '';
            var inst = $el.data('customDdInstance');
            if (inst && typeof inst.setValue === 'function') {
                inst.setValue(value, label);
            } else if (typeof window.setCustomDropdownValue === 'function') {
                window.setCustomDropdownValue(id, value);
            } else if (inst && typeof inst.setSelected === 'function') {
                inst.setSelected(value);
            }
        } finally {
            setTimeout(function () {
                isSilentDropdownUpdate = false;
            }, 0);
        }
    }

    function clearDropdown(id) {
        var $el = $('#' + id);
        if (!$el.length) return;
        if (typeof window.clearCustomDropdownById === 'function') {
            window.clearCustomDropdownById(id);
        } else {
            var inst = $el.data('customDdInstance');
            if (inst && typeof inst.clear === 'function') {
                inst.clear();
            } else {
                $el.val('');
            }
        }
    }

    function resetFilters() {
        isSilentDropdownUpdate = true;
        try {
            clearDropdown('filterCustomerTypeId');
            clearDropdown('filterDistrict');
            clearDropdown('filterEmployeeId');
            clearDropdown('filterPaymentTypeId');
            clearDropdown('filterPaymentModeId');
            clearDropdown('filterPaymentStatus');
            clearDropdown('filterExportFormat');
        } finally {
            setTimeout(function () {
                isSilentDropdownUpdate = false;
            }, 0);
        }

        $('#chkSelectAllPayments').prop('checked', false);
        $('#paymentReceiveReportTable tbody .chk-payment-item').prop('checked', false);

        applyQuickRange('3m');
        silentSetDropdownValue('filterQuickRange', '3m');
        onFilterChanged();
    }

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

        var fromEl = document.getElementById('filterFromDate');
        var toEl = document.getElementById('filterToDate');
        var fromFp = (fromEl && fromEl._flatpickr) || $('#filterFromDate').data('customFpInstance');
        var toFp = (toEl && toEl._flatpickr) || $('#filterToDate').data('customFpInstance');
        if (fromFp && typeof fromFp.set === 'function') fromFp.set('maxDate', null);
        if (toFp && typeof toFp.set === 'function') toFp.set('minDate', null);

        setDateValue('filterFromDate', from);
        setDateValue('filterToDate', to);
    }

    function initDefaultDates() {
        var now = new Date();
        var defaultFromDate = new Date(now.getFullYear(), now.getMonth() - 3, now.getDate());

        var formatDate = function (d) {
            var day = String(d.getDate()).padStart(2, '0');
            var month = String(d.getMonth() + 1).padStart(2, '0');
            var year = d.getFullYear();
            return day + '/' + month + '/' + year;
        };

        var fromStr = formatDate(defaultFromDate);
        var toStr = formatDate(now);

        var $from = $('#filterFromDate');
        var $to = $('#filterToDate');

        if (!$from.val()) {
            $from.val(fromStr);
        }
        if (!$to.val()) {
            $to.val(toStr);
        }

        var syncFlatpickr = function () {
            var fpFrom = $from.data('customFpInstance') || ($from[0] ? $from[0]._flatpickr : null);
            if (fpFrom) {
                if (!fpFrom.selectedDates || !fpFrom.selectedDates.length) {
                    fpFrom.setDate(defaultFromDate, false);
                }
                if (fpFrom.altInput && !fpFrom.altInput.value) {
                    fpFrom.altInput.value = fromStr;
                }
            } else if (window.setDate) {
                window.setDate('#filterFromDate', fromStr);
            }

            var fpTo = $to.data('customFpInstance') || ($to[0] ? $to[0]._flatpickr : null);
            if (fpTo) {
                if (!fpTo.selectedDates || !fpTo.selectedDates.length) {
                    fpTo.setDate(now, false);
                }
                if (fpTo.altInput && !fpTo.altInput.value) {
                    fpTo.altInput.value = toStr;
                }
            } else if (window.setDate) {
                window.setDate('#filterToDate', toStr);
            }

            bindFlatpickrChangeEvents();
        };

        syncFlatpickr();
        setTimeout(syncFlatpickr, 100);
        setTimeout(syncFlatpickr, 300);
    }

    var flatpickrEventsBound = false;
    function bindFlatpickrChangeEvents() {
        if (flatpickrEventsBound) return;
        var fromEl = document.getElementById('filterFromDate');
        var toEl = document.getElementById('filterToDate');

        var fpFrom = (fromEl && fromEl._flatpickr) || $('#filterFromDate').data('customFpInstance');
        var fpTo = (toEl && toEl._flatpickr) || $('#filterToDate').data('customFpInstance');

        if (!fpFrom || !fpTo) return;
        flatpickrEventsBound = true;

        if (fpFrom.config && Array.isArray(fpFrom.config.onChange)) {
            fpFrom.config.onChange.push(function () {
                if (!isProgrammaticDateUpdate) {
                    silentSetDropdownValue('filterQuickRange', 'custom');
                }
                onFilterChanged();
            });
        }

        if (fpTo.config && Array.isArray(fpTo.config.onChange)) {
            fpTo.config.onChange.push(function () {
                if (!isProgrammaticDateUpdate) {
                    silentSetDropdownValue('filterQuickRange', 'custom');
                }
                onFilterChanged();
            });
        }
    }

    function getDateValue(id) {
        var $el = $('#' + id);
        if (!$el.length) return '';

        var fp = $el.data('customFpInstance') || ($el[0] ? $el[0]._flatpickr : null);
        if (fp) {
            if (fp.selectedDates && fp.selectedDates.length > 0) {
                var d = fp.selectedDates[0];
                var day = String(d.getDate()).padStart(2, '0');
                var month = String(d.getMonth() + 1).padStart(2, '0');
                var year = d.getFullYear();
                return day + '/' + month + '/' + year;
            }
            if (fp.altInput && fp.altInput.value) {
                return fp.altInput.value.trim();
            }
        }

        var $alt = $el.siblings('.flatpickr-alt-input');
        if ($alt.length && $alt.val()) {
            return $alt.val().trim();
        }

        var rawVal = ($el.val() || '').trim();
        if (/^\d{4}-\d{2}-\d{2}$/.test(rawVal)) {
            var parts = rawVal.split('-');
            return parts[2] + '/' + parts[1] + '/' + parts[0];
        }

        return rawVal;
    }

    function getDropdownValue(id) {
        var $el = $('#' + id);
        if (!$el.length) return '';

        var inst = $el.data('customDdInstance');
        if (inst) {
            if (Array.isArray(inst.selected)) {
                return inst.selected
                    .filter(function (v) { return v !== null && v !== undefined && String(v).trim() !== '' && String(v).indexOf('Select') === -1; })
                    .join(',');
            }
            if (inst.selected !== undefined && inst.selected !== null) {
                var s = String(inst.selected).trim();
                return s.indexOf('Select') === -1 ? s : '';
            }
        }

        var val = $el.val();
        if (Array.isArray(val)) {
            return val
                .filter(function (v) { return v !== null && v !== undefined && String(v).trim() !== '' && String(v).indexOf('Select') === -1; })
                .join(',');
        }

        var textVal = (val || '').trim();
        return textVal.indexOf('Select') === -1 ? textVal : '';
    }

    function getSelectedPaymentReceiveNos() {
        var selected = [];
        $('#paymentReceiveReportTable tbody .chk-payment-item:checked').each(function () {
            var val = $(this).val() || $(this).data('id');
            if (val) {
                selected.push(String(val).trim());
            }
        });
        return selected.join(',');
    }

    function getFilterParams() {
        return {
            fromDate: getDateValue('filterFromDate'),
            toDate: getDateValue('filterToDate'),
            customerTypeId: getDropdownValue('filterCustomerTypeId'),
            district: getDropdownValue('filterDistrict'),
            employeeId: getDropdownValue('filterEmployeeId'),
            paymentTypeId: getDropdownValue('filterPaymentTypeId'),
            paymentModeId: getDropdownValue('filterPaymentModeId'),
            paymentStatus: getDropdownValue('filterPaymentStatus'),
            selectedPaymentReceiveNos: getSelectedPaymentReceiveNos()
        };
    }

    function initGrid() {
        if ($.gctlGrid && typeof $.gctlGrid.initFromModel === 'function') {
            gridTable = $.gctlGrid.initFromModel({
                gridId: 'paymentReceiveReportTable',
                extraOptions: {
                    lengthMenu: [[5, 10, 25, 100, -1], [5, 10, 25, 100, 'All']],
                    pageLength: 10,
                    columnDefs: [
                        { defaultContent: '-', targets: '_all' }
                    ],
                    drawCallback: function () {
                        var $table = $('#paymentReceiveReportTable');
                        $table.removeClass('gctl-table-loading');
                        $table.find('tbody').css('min-height', '');
                        $table.find('tbody tr.skeleton-row').remove();
                        $('#chkSelectAllPayments').prop('checked', false);

                        initInvoicePopovers();
                    }
                },
                ajaxData: function (d) {
                    var filters = getFilterParams();
                    d.fromDate = filters.fromDate;
                    d.toDate = filters.toDate;
                    d.customerTypeId = filters.customerTypeId;
                    d.district = filters.district;
                    d.employeeId = filters.employeeId;
                    d.paymentTypeId = filters.paymentTypeId;
                    d.paymentModeId = filters.paymentModeId;
                    d.paymentStatus = filters.paymentStatus;
                },
                onLoaded: function (json) {
                    isInitialized = true;
                    var $table = $('#paymentReceiveReportTable');
                    $table.removeClass('gctl-table-loading');
                    $table.find('tbody').css('min-height', '');
                    $table.find('tbody tr.skeleton-row').remove();

                    if (json && json.summary) {
                        updateKpiCards(json.summary);
                    } else {
                        updateKpiCards({ totalReceivedAmount: 0, regularAmount: 0, advanceAmount: 0, totalBankFee: 0, totalTransactions: 0 });
                    }
                    initInvoicePopovers();
                }
            });

            $('#paymentReceiveReportTable').on('xhr.dt', function (e, settings, json) {
                var $table = $('#paymentReceiveReportTable');
                $table.removeClass('gctl-table-loading');
                $table.find('tbody').css('min-height', '');
                $table.find('tbody tr.skeleton-row').remove();
                if (json && json.summary) {
                    updateKpiCards(json.summary);
                }
            });

            $('#paymentReceiveReportTable').on('error.dt', function (e, settings, techNote, message) {
                console.error('DataTables error in PaymentReceiveReport:', techNote, message);
                var $table = $('#paymentReceiveReportTable');
                $table.removeClass('gctl-table-loading');
                $table.find('tbody').html('<tr><td colspan="18" class="text-center text-muted py-3">No matching records found.</td></tr>');
            });
        }
    }

    function initInvoicePopovers() {
        if (typeof bootstrap === 'undefined' || !bootstrap.Popover) return;

        $('.inv-more-badge').each(function () {
            var existing = bootstrap.Popover.getInstance(this);
            if (existing) {
                existing.dispose();
            }
        });

        $('.inv-more-badge').each(function () {
            var badgeEl = this;
            var encodedContent = badgeEl.getAttribute('data-bs-content-html');
            var content = encodedContent ? decodeURIComponent(encodedContent) : '';

            var popover = new bootstrap.Popover(badgeEl, {
                html: true,
                trigger: 'manual',
                customClass: 'invoice-custom-popover',
                content: content,
                container: 'body',
                placement: 'auto'
            });

            var isPinned = false;
            var hideTimeout = null;

            function getTip() {
                if (popover.tip) return popover.tip;
                if (typeof popover.getTipElement === 'function') {
                    try { return popover.getTipElement(); } catch (e) { }
                }
                var popId = badgeEl.getAttribute('aria-describedby');
                if (popId) {
                    var el = document.getElementById(popId);
                    if (el) return el;
                }
                return document.querySelector('.popover.invoice-custom-popover');
            }

            function showPopover() {
                clearTimeout(hideTimeout);

                // Hide any other open popovers
                $('.inv-more-badge').not(badgeEl).each(function () {
                    var other = bootstrap.Popover.getInstance(this);
                    if (other) {
                        other.hide();
                    }
                    $(this).removeClass('active-popover');
                });

                popover.show();
                $(badgeEl).addClass('active-popover');

                // Bind hover events to popover container so mouse over popover keeps it visible
                setTimeout(function () {
                    var tip = getTip();
                    if (tip) {
                        $(tip).off('mouseenter.invPop mouseleave.invPop')
                            .on('mouseenter.invPop', function () {
                                clearTimeout(hideTimeout);
                            })
                            .on('mouseleave.invPop', function () {
                                if (!isPinned) {
                                    scheduleHide();
                                }
                            });
                    }
                }, 50);
            }

            function scheduleHide() {
                if (isPinned) return;
                clearTimeout(hideTimeout);
                hideTimeout = setTimeout(function () {
                    popover.hide();
                    $(badgeEl).removeClass('active-popover');
                }, 350);
            }

            $(badgeEl).off('mouseenter mouseleave click')
                .on('mouseenter', function () {
                    if (!isPinned) {
                        showPopover();
                    }
                })
                .on('mouseleave', function () {
                    scheduleHide();
                })
                .on('click', function (e) {
                    e.stopPropagation();
                    isPinned = !isPinned;
                    if (isPinned) {
                        showPopover();
                    } else {
                        popover.hide();
                        $(badgeEl).removeClass('active-popover');
                    }
                });
        });

        // Close when clicking outside of any badge or popover
        $(document).off('click.invoicePopover').on('click.invoicePopover', function (e) {
            if (!$(e.target).closest('.inv-more-badge, .popover').length) {
                $('.inv-more-badge').each(function () {
                    var p = bootstrap.Popover.getInstance(this);
                    if (p) {
                        p.hide();
                    }
                    $(this).removeClass('active-popover');
                });
            }
        });
    }

    function updateKpiCards(summary) {
        if (!summary) {
            summary = { totalReceivedAmount: 0, regularAmount: 0, advanceAmount: 0, totalBankFee: 0, totalTransactions: 0 };
        }
        $('#stat_TotalReceived').text(formatNumber(summary.totalReceivedAmount));
        $('#stat_RegularAmount').text(formatNumber(summary.regularAmount));
        $('#stat_AdvanceAmount').text(formatNumber(summary.advanceAmount));
        $('#stat_TotalBankFee').text(formatNumber(summary.totalBankFee));
        $('#stat_TotalTransactions').text(summary.totalTransactions || 0);

        $('#footerPaymentAmount').text(formatNumber(summary.totalReceivedAmount));
        $('#footerBankFee').text(formatNumber(summary.totalBankFee));
    }

    function formatNumber(val) {
        if (val === null || val === undefined || isNaN(val)) return '0.00';
        return parseFloat(val).toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function onFilterChanged() {
        clearTimeout(filterDebounceTimer);
        filterDebounceTimer = setTimeout(function () {
            reloadGrid();
        }, 120);
    }

    function reloadGrid() {
        if ($.gctlGrid && typeof $.gctlGrid.reload === 'function') {
            $.gctlGrid.reload('paymentReceiveReportTable', true);
        } else if (gridTable && gridTable.ajax) {
            gridTable.ajax.reload(null, true);
        } else {
            var $table = $('#paymentReceiveReportTable');
            if ($.fn.DataTable && $.fn.DataTable.isDataTable($table)) {
                $table.DataTable().ajax.reload(null, true);
            }
        }
    }

    function openPreviewModal() {
        var filters = getFilterParams();
        var queryParams = $.param(filters);
        var previewUrl = '/PaymentReceiveReport/PreviewPdf?' + queryParams;
        const toUrl = u => (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(u) : u;
        var fullUrl = toUrl(previewUrl);

        $('#paymentReceiveModalHeaderSpinner').show();
        $('#paymentReceiveModalPdfFrame').attr('src', fullUrl);
        $('#btnPaymentReceiveModalOpenNewTab').attr('href', fullUrl);

        var modalEl = document.getElementById('paymentReceivePreviewModal');
        if (modalEl && typeof bootstrap !== 'undefined') {
            var modalInstance = bootstrap.Modal.getOrCreateInstance(modalEl);
            modalInstance.show();
        } else {
            $('#paymentReceiveModalHeaderSpinner').hide();
            window.open(fullUrl, '_blank');
        }
    }

    // Modal Action Bindings
    $(document).on('click', '#btnPaymentReceiveModalDownloadPdf', function () {
        exportReport('PDF');
    });

    $(document).on('click', '#btnPaymentReceiveModalDownloadExcel', function () {
        exportReport('EXCEL');
    });

    $(document).on('hidden.bs.modal', '#paymentReceivePreviewModal', function () {
        $('#paymentReceiveModalHeaderSpinner').hide();
        $('#paymentReceiveModalPdfFrame').attr('src', '');
    });

    function exportReport(format) {
        var filters = getFilterParams();
        filters.format = format;
        var queryParams = $.param(filters);
        const toUrl = u => (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(u) : u;
        window.location.href = toUrl('/PaymentReceiveReport/Export?' + queryParams);
    }

    var isExporting = false;
    function handleExportAction(action) {
        if (!action || isExporting) return;
        isExporting = true;
        var act = String(action).trim().toUpperCase();

        if (act === 'PREVIEW' || act.indexOf('PREVIEW') !== -1) {
            openPreviewModal();
        } else if (act === 'PDF') {
            exportReport('PDF');
        } else if (act === 'EXCEL' || act === 'XLSX') {
            exportReport('EXCEL');
        }

        setTimeout(function () {
            clearDropdown('filterExportFormat');
            isExporting = false;
        }, 400);
    }

    function bindEvents() {
        // Quick Range selection (single change handler - avoids double firing)
        $(document).on('change', '#filterQuickRange', function () {
            if (isSilentDropdownUpdate) return;
            var val = $(this).val();
            if (val && val !== 'custom') {
                applyQuickRange(val);
                onFilterChanged();
            }
        });

        // Date change (only on change, not every keyup)
        $(document).on('change', '#filterFromDate, #filterToDate', function () {
            if (isProgrammaticDateUpdate) return;
            silentSetDropdownValue('filterQuickRange', 'custom');
            onFilterChanged();
        });

        // Filter dropdown changes (custom-select-2 triggers native change)
        $('#filterCustomerTypeId, #filterDistrict, #filterEmployeeId, #filterPaymentTypeId, #filterPaymentModeId, #filterPaymentStatus').on('change', function () {
            if (isSilentDropdownUpdate) return;
            onFilterChanged();
        });

        // Export Dropdown (single change handler with re-entrancy guard)
        $('#filterExportFormat').on('change', function () {
            if (isSilentDropdownUpdate) return;
            var val = $(this).val();
            if (val) {
                handleExportAction(val);
            }
        });

        // Reset Filters button
        $('#btnResetFilters').on('click', function (e) {
            e.preventDefault();
            resetFilters();
        });

        // Hide preview spinner once PDF iframe finishes loading
        $('#paymentReceiveModalPdfFrame').on('load', function () {
            $('#paymentReceiveModalHeaderSpinner').hide();
        });
    }

})(jQuery);
