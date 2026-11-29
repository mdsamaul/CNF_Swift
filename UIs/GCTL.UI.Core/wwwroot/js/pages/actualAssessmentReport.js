/**
 * DATE WISE/JOB/INOVICE/CUSTOMER WISE ACTUAL ASSESSMENT REPORT Frontend Controller
 * High-performance millisecond grid renderer & exporter
 */
$(document).ready(function () {
    let currentPage = 1;
    let pageSize = 10;
    let sortColumn = 'Date';
    let sortOrder = 'DESC';

    // Set Date Value safely with flatpickr & window.setDate
    function setDateValue(selector, d) {
        if (!d || isNaN(d.getTime())) return;
        const dd = String(d.getDate()).padStart(2, '0');
        const mm = String(d.getMonth() + 1).padStart(2, '0');
        const yyyy = d.getFullYear();
        const dmy = `${dd}/${mm}/${yyyy}`;

        if (typeof window.setDate === 'function') {
            try {
                window.setDate(selector, dmy);
            } catch (e) { }
        }

        const $el = $(selector);
        $el.val(dmy);

        const fp = $el.data('customFpInstance') || ($el[0] ? $el[0]._flatpickr : null);
        if (fp && fp.config) {
            try {
                fp.setDate(d, false);
            } catch (e) { }
            if (fp.altInput) {
                fp.altInput.value = dmy;
            }
        }

        const $alt = $el.next('.flatpickr-alt-input, .custom-datepicker');
        if ($alt.length) {
            $alt.val(dmy);
        }
    }

    function applyQuickRange(range) {
        const today = new Date();
        let fromDate = null;
        let toDate = new Date();

        switch (range) {
            case 'today':
                fromDate = new Date();
                break;
            case '7d':
            case 'last7':
                fromDate = new Date();
                fromDate.setDate(today.getDate() - 7);
                break;
            case '30d':
            case 'last30':
                fromDate = new Date();
                fromDate.setDate(today.getDate() - 30);
                break;
            case 'this_month':
            case 'thisMonth':
                fromDate = new Date(today.getFullYear(), today.getMonth(), 1);
                break;
            case '3m':
            case 'last90':
                fromDate = new Date();
                fromDate.setMonth(today.getMonth() - 3);
                break;
            case 'this_year':
            case 'thisYear':
                fromDate = new Date(today.getFullYear(), 0, 1);
                break;
            default:
                break;
        }

        if (fromDate) {
            setDateValue('#fDateFrom', fromDate);
            setDateValue('#fDateTo', toDate);
        }
    }

    // Set Default Date Range (Last 3 Months)
    applyQuickRange('3m');

    // Load initial data
    loadGridData(1);

    // Quick Date Range Handler (Native & Custom Dropdown click)
    $(document).on('change', '#fDateRange', function () {
        const val = $(this).val();
        if (val) {
            applyQuickRange(val);
            loadGridData(1);
        }
    });

    $(document).on('click', '#fDateRange ~ .custom-dd-wrapper .custom-dd-option', function () {
        const val = $(this).data('value') || $(this).attr('data-id') || $(this).text().trim();
        if (val) {
            applyQuickRange(val);
            loadGridData(1);
        }
    });

    // Date From / Date To changes automatically triggers loadGridData
    $(document).on('change input', '#fDateFrom, #fDateTo', function () {
        loadGridData(1);
    });

    // Auto filter on dropdown change
    $(document).on('change', '#fModeOfShipment, #fTypeOfDoc, #fImporterName, #fJobNo', function () {
        loadGridData(1);
    });

    // Listen to custom-select-multi / custom-select-single option clicks & tag remove
    $(document).on('click', '.filter-section .custom-dd-option, .filter-section .custom-dd-clear, .filter-section .custom-dd-tag-remove, .filter-section .custom-dd-select-all', function () {
        setTimeout(function () {
            loadGridData(1);
        }, 50);
    });

    // Cascading: When Customer changes, reload Job Nos for that customer
    $(document).on('change', '#fCustomer', function () {
        const customerId = getFilterVal('#fCustomer');
        loadJobsByCustomer(customerId);
        loadGridData(1);
    });

    function loadJobsByCustomer(customerId) {
        $.ajax({
            url: '/ActualAssessmentReport/GetJobsByCustomer',
            type: 'GET',
            data: { customerId: customerId || '' },
            success: function (res) {
                if (res.success && res.jobs) {
                    let opts = '';
                    res.jobs.forEach(function (j) {
                        opts += `<option value="${escapeHtml(j)}">${escapeHtml(j)}</option>`;
                    });
                    $('#fJobNo').html(opts);
                    // Reinit custom-select-multi dropdown using project standard helper
                    if (typeof window.reinitCustomDropdownById === 'function') {
                        window.reinitCustomDropdownById('fJobNo');
                    } else if (typeof window.initCustomDropdowns === 'function') {
                        window.initCustomDropdowns('#fJobNo', true);
                    }
                }
            }
        });
    }

    function openPreviewModal() {
        const params = getFilterParams();
        params.format = 'Preview';
        const q = $.param(params);
        const toUrl = u => (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(u) : u;
        const url = toUrl(`/ActualAssessmentReport/Preview?${q}`);

        $('#actualAssessmentModalPdfFrame').attr('src', url);
        $('#btnActualAssessmentModalOpenNewTab').attr('href', url);

        const modalEl = document.getElementById('actualAssessmentPreviewModal');
        if (modalEl && typeof bootstrap !== 'undefined') {
            const modalInstance = bootstrap.Modal.getOrCreateInstance(modalEl);
            modalInstance.show();
        } else {
            window.open(url, '_blank');
        }
    }

    function exportFile(format) {
        const params = getFilterParams();
        params.format = format || 'PDF';
        const q = $.param(params);
        const toUrl = u => (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(u) : u;
        window.location.href = toUrl(`/ActualAssessmentReport/Download?${q}`);
    }

    function handleExportAction(format) {
        if (!format) return;
        const fmt = String(format).trim().toLowerCase();

        if (fmt === 'preview') {
            openPreviewModal();
        } else if (fmt === 'excel') {
            exportFile('Excel');
        } else if (fmt === 'csv') {
            exportFile('CSV');
        } else {
            exportFile('PDF');
        }

        // Reset dropdown after trigger
        setTimeout(() => {
            if (typeof window.clearCustomDropdownById === 'function') {
                window.clearCustomDropdownById('fFormat');
            }
            $('#fFormat').val('').trigger('change.select2');
        }, 300);
    }

    // Select Exp. Format dropdown change - directly triggers action matching screenshot
    $('#fFormat').on('change', function () {
        const format = $(this).val();
        if (!format) return;
        handleExportAction(format);
    });

    // Custom dropdown click delegation for fFormat
    $(document).on('click', '.filter-section .custom-dd-item, .filter-section .custom-dd-menu li, .filter-section .custom-dropdown-menu .dropdown-item', function () {
        const $wrapper = $(this).closest('.custom-dd-wrapper, .custom-dropdown-wrapper');
        const $origSelect = $wrapper.find('select#fFormat');
        if ($origSelect.length) {
            const val = $(this).data('value') || $(this).attr('data-value') || $(this).text().trim();
            if (val && val !== 'Select Exp. Format' && val !== '--Select Exp. Format--') {
                handleExportAction(val);
            }
        }
    });

    // Modal Download Buttons
    $('#btnActualAssessmentModalDownloadPdf').on('click', function () {
        exportFile('PDF');
    });

    $('#btnActualAssessmentModalDownloadExcel').on('click', function () {
        exportFile('Excel');
    });

    // Clear iframe when preview modal hides
    $('#actualAssessmentPreviewModal').on('hidden.bs.modal', function () {
        $('#actualAssessmentModalPdfFrame').attr('src', '');
    });

    function getFilterVal(selector) {
        const $el = $(selector);
        if (!$el.length) return '';
        const inst = $el.data('customDdInstance');
        if (inst) {
            if (Array.isArray(inst.selected)) {
                return inst.selected.filter(function (v) { return !!v; }).join(',');
            }
            if (inst.selected !== undefined && inst.selected !== null) {
                return String(inst.selected).trim();
            }
        }
        const val = $el.val();
        if (Array.isArray(val)) {
            return val.filter(function (v) { return !!v; }).join(',');
        }
        return (val || '').trim();
    }

    function getSelectedTCs() {
        const checked = [];
        $('.row-checkbox:checked').each(function () {
            const v = $(this).val();
            if (v && v.trim() !== '') {
                checked.push(v.trim());
            }
        });
        return checked.join(',');
    }

    function getSelectedTCs() {
        const checked = [];
        $('.row-checkbox:checked').each(function () {
            const v = $(this).val();
            if (v && v.trim() !== '') {
                checked.push(v.trim());
            }
        });
        return checked.join(',');
    }

    function getFilterParams() {
        return {
            dateFrom: $('#fDateFrom').val() || '',
            dateTo: $('#fDateTo').val() || '',
            modeOfShipment: getFilterVal('#fModeOfShipment'),
            typeOfDoc: getFilterVal('#fTypeOfDoc'),
            customerId: getFilterVal('#fCustomer'),
            importerName: getFilterVal('#fImporterName'),
            jobNo: getFilterVal('#fJobNo'),
            searchTerm: $('#globalSearch').val() || '',
            selectedTCs: getSelectedTCs(),
            pageNumber: currentPage,
            pageSize: pageSize,
            sortColumn: sortColumn,
            sortOrder: sortOrder
        };
    }

    function loadGridData(page) {
        if (page) currentPage = page;
        const params = getFilterParams();

        $('#gridTbody').html(`
            <tr>
                <td colspan="12" class="text-center py-4 text-muted">
                    <i class="fa-solid fa-spinner fa-spin me-2"></i> Fetching Assessment Records...
                </td>
            </tr>
        `);

        $.ajax({
            url: '/ActualAssessmentReport/GetGridData',
            type: 'GET',
            data: params,
            success: function (res) {
                if (res.success && res.data) {
                    renderGrid(res.data);
                } else {
                    $('#gridTbody').html(`<tr><td colspan="12" class="text-center py-4 text-danger">${res.message || 'Error loading data'}</td></tr>`);
                }
            },
            error: function (err) {
                $('#gridTbody').html(`<tr><td colspan="12" class="text-center py-4 text-danger">Server connection error</td></tr>`);
            }
        });
    }

    function renderGrid(data) {
        const items = data.items || [];
        const summary = data.summary || {};
        const total = data.totalCount || 0;

        // Update KPIs
        $('#kpiTotalRecords').text(Number(summary.totalRecords || 0).toLocaleString());
        $('#kpiTotalInvoiceUSD').text('$' + Number(summary.totalInvoiceUSD || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 }));
        $('#kpiTotalAssessmentBDT').text('৳' + Number(summary.totalAssessmentBDT || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 }));
        
        const modeText = $('#fModeOfShipment option:selected').text();
        $('#kpiActiveMode').text(modeText || 'All Modes');

        // Foot Grand Total
        $('#footGrandTotalUSD').text('$' + Number(summary.totalInvoiceUSD || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 }));
        $('#footGrandTotalBDT').text('৳' + Number(summary.totalAssessmentBDT || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 }));

        let tbody = '';
        let pageUSD = 0;
        let pageBDT = 0;

        if (items.length === 0) {
            tbody = `<tr><td colspan="13" class="text-center py-4 text-muted">No assessment records found matching criteria.</td></tr>`;
        } else {
            items.forEach(function (it) {
                pageUSD += Number(it.invoiceValueUSD || 0);
                pageBDT += Number(it.assessableValueBDT || 0);

                const typeBadge = it.typeOfDoc === 'Export' 
                    ? '<span class="badge bg-success">Export</span>' 
                    : '<span class="badge bg-primary">Import</span>';

                tbody += `
                    <tr>
                        <td class="text-center align-middle">
                            <input type="checkbox" class="form-check-input row-checkbox m-0 shadow-none" value="${escapeHtml(it.tc)}" data-job="${escapeHtml(it.jobNo)}" />
                        </td>
                        <td class="text-center fw-semibold">${it.dateFormatted}</td>
                        <td class="fw-bold text-primary font-monospace">${escapeHtml(it.jobNo)}</td>
                        <td>${escapeHtml(it.customerName)}</td>
                        <td>${escapeHtml(it.importerName || '-')}</td>
                        <td>${escapeHtml(it.modeOfShipment || '-')}</td>
                        <td class="text-center">${typeBadge}</td>
                        <td>${escapeHtml(it.invoiceNo || '-')}</td>
                        <td class="text-end fw-semibold">${it.invoiceValueUSD > 0 ? '$' + Number(it.invoiceValueUSD).toLocaleString(undefined, { minimumFractionDigits: 2 }) : '-'}</td>
                        <td class="text-center text-muted">${it.blDateFormatted}</td>
                        <td class="fw-bold text-dark font-monospace">${escapeHtml(it.assessmentNo || '-')}</td>
                        <td class="text-end text-muted">${it.assessableRateBDT > 0 ? Number(it.assessableRateBDT).toFixed(2) : '-'}</td>
                        <td class="text-end fw-bold text-success">${it.assessableValueBDT > 0 ? '৳' + Number(it.assessableValueBDT).toLocaleString(undefined, { minimumFractionDigits: 2 }) : '-'}</td>
                    </tr>
                `;
            });
        }

        $('#gridTbody').html(tbody);
        $('#pageSubTotalUSD').text('$' + pageUSD.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 }));
        $('#pageSubTotalBDT').text('৳' + pageBDT.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 }));

        // Pagination Info
        const displayPageSize = pageSize < 0 ? total : pageSize;
        const start = total === 0 ? 0 : (currentPage - 1) * displayPageSize + 1;
        const end = pageSize < 0 ? total : Math.min(currentPage * displayPageSize, total);
        $('#gridInfo').text(`Showing ${start} to ${end} of ${total.toLocaleString()} entries`);

        if (pageSize < 0) {
            $('#gridPager').empty();
        } else {
            renderPagination(data.totalPages || 0, currentPage);
        }
    }

    function renderPagination(totalPages, current) {
        if (totalPages <= 1) {
            $('#gridPager').empty();
            return;
        }

        let html = '';
        html += `<button type="button" class="aar-page-btn ${current === 1 ? 'disabled' : ''}" data-page="${current - 1}"><i class="fa-solid fa-angle-left"></i></button>`;

        let startP = Math.max(1, current - 2);
        let endP = Math.min(totalPages, current + 2);

        if (startP > 1) {
            html += `<button type="button" class="aar-page-btn" data-page="1">1</button>`;
            if (startP > 2) html += `<span class="px-1 text-muted">...</span>`;
        }

        for (let i = startP; i <= endP; i++) {
            html += `<button type="button" class="aar-page-btn ${i === current ? 'active' : ''}" data-page="${i}">${i}</button>`;
        }

        if (endP < totalPages) {
            if (endP < totalPages - 1) html += `<span class="px-1 text-muted">...</span>`;
            html += `<button type="button" class="aar-page-btn" data-page="${totalPages}">${totalPages}</button>`;
        }

        html += `<button type="button" class="aar-page-btn ${current === totalPages ? 'disabled' : ''}" data-page="${current + 1}"><i class="fa-solid fa-angle-right"></i></button>`;

        $('#gridPager').html(html);
    }

    // Page Click Handler
    $(document).on('click', '.aar-page-btn:not(.disabled):not(.active)', function () {
        const page = parseInt($(this).data('page'));
        if (page > 0) loadGridData(page);
    });

    // Page Size Change
    $('#pageSize').on('change', function () {
        pageSize = parseInt($(this).val());
        loadGridData(1);
    });

    // Sort Handler
    $(document).on('click', 'th.sortable', function () {
        const col = $(this).data('col');
        if (sortColumn === col) {
            sortOrder = sortOrder === 'ASC' ? 'DESC' : 'ASC';
        } else {
            sortColumn = col;
            sortOrder = 'DESC';
        }
        loadGridData(1);
    });

    // Search Buttons
    $('#btnSearch').on('click', function () {
        loadGridData(1);
    });

    let searchTimeout = null;
    $('#globalSearch').on('keyup', function () {
        clearTimeout(searchTimeout);
        searchTimeout = setTimeout(function () {
            loadGridData(1);
        }, 400);
    });

    // Reset Button
    $('#btnReset').on('click', function () {
        $('#filterForm')[0].reset();
        $('#fDateRange').val('last90');
        applyQuickRange('last90');
        $('#globalSearch').val('');
        sortColumn = 'Date';
        sortOrder = 'DESC';
        loadGridData(1);
    });

    // Export & Preview Button
    $('#btnExecuteExport').on('click', function () {
        const format = $('#fFormat').val() || 'Preview';
        const params = getFilterParams();
        params.format = format;

        const q = $.param(params);

        const toUrl = u => (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(u) : u;
        if (format === 'Preview') {
            window.open(toUrl(`/ActualAssessmentReport/Preview?${q}`), '_blank');
        } else {
            window.location.href = toUrl(`/ActualAssessmentReport/Download?${q}`);
        }
    });

    // Check All Checkbox Handler
    $(document).on('change', '#checkAllAssessment', function () {
        const isChecked = $(this).is(':checked');
        $('.row-checkbox').prop('checked', isChecked);
    });

    $(document).on('change', '.row-checkbox', function () {
        const total = $('.row-checkbox').length;
        const checked = $('.row-checkbox:checked').length;
        $('#checkAllAssessment').prop('checked', total > 0 && total === checked);
    });

    function escapeHtml(text) {
        if (!text) return '';
        return String(text)
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;")
            .replace(/"/g, "&quot;")
            .replace(/'/g, "&#039;");
    }
});
