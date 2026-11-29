/**
 * General Ledger Report matching School ERP Mockup Design & Grid
 * With custom-select-single and Flatpickr plugins integration
 */

(function () {
    'use strict';

    let fpFrom = null;
    let fpTo = null;
    let isQuickRangeApplying = false;

    let currentItems = [];
    let currentPage = 1;
    let pageSize = 100;
    let currentReportSummary = null;

    function pad2(n) {
        return String(n).padStart(2, '0');
    }

    function toDateStr(d) {
        return `${d.getFullYear()}-${pad2(d.getMonth() + 1)}-${pad2(d.getDate())}`;
    }

    function calculateQuickRange(code) {
        const today = new Date();
        let from = new Date(today);
        let to = new Date(today);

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
                return null;
        }

        return { from: toDateStr(from), to: toDateStr(to) };
    }

    function setQuickRangeDropdownValue(val) {
        var $el = $('#filterQuickRange');
        if (!$el.length) return;
        $el.val(val);
        var inst = $el.data('customDdInstance');
        if (inst && typeof inst.setValue === 'function') {
            if (!val) {
                inst.clear();
            } else {
                inst.setValue(val);
            }
        }
    }

    function applyQuickRange(code) {
        if (!code || code === 'custom') return;
        const dates = calculateQuickRange(code);
        if (!dates) return;

        isQuickRangeApplying = true;
        if (fpFrom) {
            fpFrom.setDate(dates.from, false);
        } else {
            $('#fFrom').val(dates.from);
        }
        if (fpTo) {
            fpTo.setDate(dates.to, false);
            if (fpFrom) fpTo.set('minDate', dates.from);
        } else {
            $('#fTo').val(dates.to);
        }
        isQuickRangeApplying = false;

        loadReport();
    }

    const fmt = n => {
        n = Math.round((+n + Number.EPSILON) * 100) / 100;
        if (!n) n = 0;
        return n.toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    };

    const taka = n => '৳ ' + fmt(n);
    const bl = n => Math.abs(n) < .005 ? '0.00' : fmt(Math.abs(n)) + (n > 0 ? ' Dr' : ' Cr');
    const takaBl = n => Math.abs(n) < .005 ? '৳ 0.00' : '৳ ' + fmt(Math.abs(n)) + (n > 0 ? ' Dr' : ' Cr');
    const esc = s => String(s ?? '').replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
    const card = (l, v, s, c) => `<div class="card-box ${c || ''}"><span>${l}</span><div class="big">${v}</div>${s ? `<small>${s}</small>` : ''}</div>`;

    function toast(m, c) {
        const t = document.getElementById('toast');
        if (!t) return;
        t.textContent = m;
        t.className = c || '';
        t.style.display = 'block';
        clearTimeout(t._t);
        t._t = setTimeout(() => t.style.display = 'none', 3200);
    }

    function getFilterVal(id) {
        return $('#' + id).val();
    }

    function initDatePickers() {
        if (typeof flatpickr !== 'undefined') {
            const initialFrom = $('#fFrom').val();
            const initialTo = $('#fTo').val();

            fpFrom = flatpickr('#fFrom', {
                dateFormat: "Y-m-d",
                altInput: true,
                altFormat: "d/m/Y",
                defaultDate: initialFrom,
                allowInput: true,
                onChange: function (selectedDates) {
                    if (selectedDates.length > 0 && fpTo) {
                        fpTo.set('minDate', selectedDates[0]);
                    }
                    if (!isQuickRangeApplying) {
                        setQuickRangeDropdownValue('custom');
                    }
                    loadReport();
                },
                onClose: function () {
                    loadReport();
                }
            });

            fpTo = flatpickr('#fTo', {
                dateFormat: "Y-m-d",
                altInput: true,
                altFormat: "d/m/Y",
                defaultDate: initialTo,
                allowInput: true,
                onChange: function () {
                    if (!isQuickRangeApplying) {
                        setQuickRangeDropdownValue('custom');
                    }
                    loadReport();
                },
                onClose: function () {
                    loadReport();
                }
            });
        }
    }

    function toIso(val) {
        if (!val) return null;
        if (val.indexOf('/') !== -1) {
            const parts = val.split('/');
            if (parts.length === 3) return `${parts[2]}-${parts[1].padStart(2, '0')}-${parts[0].padStart(2, '0')}`;
        }
        return val;
    }

    function getFromDateIso() {
        if (fpFrom && fpFrom.selectedDates && fpFrom.selectedDates.length > 0) {
            return toDateStr(fpFrom.selectedDates[0]);
        }
        const val = $('#fFrom').val();
        const iso = toIso(val);
        if (iso) return iso;
        const q = calculateQuickRange('3m');
        return q ? q.from : null;
    }

    function getToDateIso() {
        if (fpTo && fpTo.selectedDates && fpTo.selectedDates.length > 0) {
            return toDateStr(fpTo.selectedDates[0]);
        }
        const val = $('#fTo').val();
        const iso = toIso(val);
        if (iso) return iso;
        const q = calculateQuickRange('3m');
        return q ? q.to : null;
    }

    function getAccountHeadValue() {
        const val = $('#fAcc').val();
        if (Array.isArray(val)) {
            return val.filter(v => v && String(v).trim() !== '').join(',');
        }
        return val ? String(val) : '';
    }

    let loadReportTimer = null;
    function loadReport() {
        clearTimeout(loadReportTimer);
        loadReportTimer = setTimeout(executeLoadReport, 40);
    }

    function executeLoadReport() {
        const company = getFilterVal('fCo');
        const branch = getFilterVal('fBr');
        const accountHead = getAccountHeadValue();
        const fromDate = getFromDateIso();
        const toDate = getToDateIso();

        $('#glTableBody').html(`<tr><td colspan="8" class="text-center py-4 text-muted"><i class="fas fa-spinner fa-spin me-2"></i>Loading General Ledger data...</td></tr>`);

        $.ajax({
            url: '/GeneralLedgerReport/GetReport',
            type: 'GET',
            data: {
                CompanyCode: company,
                BranchCode: branch,
                GeneralLedgerCodeNo: accountHead,
                FromDate: fromDate,
                ToDate: toDate
            },
            success: function (res) {
                if (res && res.success && res.data) {
                    render(res.data);
                } else {
                    renderEmpty(res ? res.message : 'No data found.');
                }
            },
            error: function () {
                renderEmpty('An error occurred while loading the ledger.');
            }
        });
    }

    function render(d) {
        currentReportSummary = d;
        currentItems = d.items || [];
        currentPage = 1;

        // Synchronize account head selection only if currently completely empty
        const curAcc = $('#fAcc').val();
        const hasSelection = Array.isArray(curAcc) ? curAcc.length > 0 : (!!curAcc && curAcc !== 'All');
        if (!hasSelection && d.accountCode && d.accountCode !== 'ALL') {
            if (typeof window.setCustomDropdownValue === 'function') {
                window.setCustomDropdownValue('fAcc', d.accountCode, d.accountName);
            } else {
                $('#fAcc').val(d.accountCode);
            }
        }

        // Subtitle and headers
        if (d.companyName) {
            $('#coName').text(d.companyName + ' · Amounts in Bangladeshi Taka (৳)');
            $('#pheadCo').text(d.companyName);
        }
        const accountLabel = d.accountName ? `${d.accountCode} – ${d.accountName}` : d.accountCode;
        $('#pheadSub').text(`${accountLabel} · ${d.fromDateFormatted} to ${d.toDateFormatted} · ${d.branchName || 'All branches'}`);

        // Subtitle and Breadcrumb Path
        $('#glSub').text(`${accountLabel} · ${d.fromDateFormatted} to ${d.toDateFormatted}`);
        $('#glPath').text(d.hierarchyPath || '');

        // 4 KPI Summary Cards matching Mockup
        const cardsHtml =
            card('Opening balance', takaBl(d.openingBalance), d.fromDateFormatted) +
            card('Total debit', taka(d.totalDebit)) +
            card('Total credit', taka(d.totalCredit)) +
            card('Closing balance', takaBl(d.closingBalance), d.accountName, 'ok');

        $('#c-gl').html(cardsHtml);

        renderPage();
    }

    function renderPage() {
        const d = currentReportSummary;
        if (!d) return;

        const totalItems = currentItems.length;
        const effectivePageSize = pageSize === 'all' ? totalItems : parseInt(pageSize, 10);
        const totalPages = effectivePageSize > 0 ? Math.max(1, Math.ceil(totalItems / effectivePageSize)) : 1;

        if (currentPage > totalPages) currentPage = totalPages;
        if (currentPage < 1) currentPage = 1;

        const startIdx = (currentPage - 1) * effectivePageSize;
        const endIdx = effectivePageSize === totalItems ? totalItems : Math.min(startIdx + effectivePageSize, totalItems);
        const pageItems = currentItems.slice(startIdx, endIdx);

        const tbody = $('#glTableBody');
        tbody.empty();

        const rows = [];
        // 1. Opening balance row: tr.l2 (shown on page 1)
        if (currentPage === 1) {
            const opDr = d.openingBalance > 0 ? fmt(d.openingBalance) : '0.00';
            const opCr = d.openingBalance < 0 ? fmt(Math.abs(d.openingBalance)) : '0.00';
            rows.push(`<tr class="l2">` +
                `<td>${esc(d.fromDateFormatted)}</td>` +
                `<td></td>` +
                `<td></td>` +
                `<td class="fw-bold">Balance Forward</td>` +
                `<td></td>` +
                `<td class="num">${opDr}</td>` +
                `<td class="num">${opCr}</td>` +
                `<td class="num fw-semibold">${bl(d.openingBalance)}</td>` +
                `</tr>`);
        }

        // 2. Transaction Rows for this page
        if (pageItems.length > 0) {
            pageItems.forEach(function (tx) {
                rows.push(`<tr>` +
                    `<td>${esc(tx.dateFormatted)}</td>` +
                    `<td class="fw-bold" style="color: var(--gl-pri);">${esc(tx.voucherNo)}</td>` +
                    `<td style="color: var(--gl-mut);">${esc(tx.invoiceNo || '')}</td>` +
                    `<td>${esc(tx.narration || '')}</td>` +
                    `<td>${esc(tx.counterHead || '')}</td>` +
                    `<td class="num">${tx.debit > 0 ? fmt(tx.debit) : '0.00'}</td>` +
                    `<td class="num">${tx.credit > 0 ? fmt(tx.credit) : '0.00'}</td>` +
                    `<td class="num fw-semibold">${bl(tx.runningBalance)}</td>` +
                    `</tr>`);
            });
        } else {
            rows.push(`<tr><td colspan="8" class="empty-cell">No transactions in this period.</td></tr>`);
        }

        // 3. Total / Closing row: tr.tot (shown on last page or when all viewed)
        if (currentPage === totalPages || effectivePageSize === totalItems) {
            const totDr = d.totalDebit + (d.openingBalance > 0 ? d.openingBalance : 0);
            const totCr = d.totalCredit + (d.openingBalance < 0 ? Math.abs(d.openingBalance) : 0);
            rows.push(`<tr class="tot">` +
                `<td colspan="5">Total</td>` +
                `<td class="num">${fmt(totDr)}</td>` +
                `<td class="num">${fmt(totCr)}</td>` +
                `<td class="num">${bl(d.closingBalance)}</td>` +
                `</tr>`);
        }

        tbody.html(rows.join(''));

        // Pagination Controls
        const $pCont = $('#glPaginationContainer');
        if (totalItems > 50) {
            $pCont.css('display', 'flex');
            $('#glPageInfo').html(`Showing <b>${totalItems === 0 ? 0 : startIdx + 1}</b> to <b>${endIdx}</b> of <b>${fmt(totalItems).replace('.00', '')}</b> entries`);
            $('#glPageCurrent').text(`${currentPage} / ${totalPages}`);

            $('#btnPageFirst, #btnPagePrev').prop('disabled', currentPage <= 1);
            $('#btnPageNext, #btnPageLast').prop('disabled', currentPage >= totalPages);
        } else {
            $pCont.hide();
        }
    }

    function renderEmpty(msg) {
        currentReportSummary = null;
        currentItems = [];
        $('#glPaginationContainer').hide();
        $('#c-gl').html(
            card('Opening balance', '৳ 0.00', '') +
            card('Total debit', '৳ 0.00') +
            card('Total credit', '৳ 0.00') +
            card('Closing balance', '৳ 0.00', '', 'bad')
        );
        $('#glSub').text('');
        $('#glPath').text('');
        $('#glTableBody').html(`<tr><td colspan="8" class="empty-cell">${esc(msg)}</td></tr>`);
    }

    function exportExcel() {
        const company = getFilterVal('fCo') || '';
        const branch = getFilterVal('fBr') || '';
        const accountHead = getAccountHeadValue();
        const fromDate = getFromDateIso() || '';
        const toDate = getToDateIso() || '';

        const url = `/GeneralLedgerReport/ExportExcel?CompanyCode=${encodeURIComponent(company)}&BranchCode=${encodeURIComponent(branch)}&GeneralLedgerCodeNo=${encodeURIComponent(accountHead)}&FromDate=${encodeURIComponent(fromDate)}&ToDate=${encodeURIComponent(toDate)}`;
        const toUrl = u => (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(u) : u;
        window.location.href = toUrl(url);
    }

    function previewPdf() {
        const company = getFilterVal('fCo') || '';
        const branch = getFilterVal('fBr') || '';
        const accountHead = getAccountHeadValue();
        const fromDate = getFromDateIso() || '';
        const toDate = getToDateIso() || '';

        const url = `/GeneralLedgerReport/ExportPdf?CompanyCode=${encodeURIComponent(company)}&BranchCode=${encodeURIComponent(branch)}&GeneralLedgerCodeNo=${encodeURIComponent(accountHead)}&FromDate=${encodeURIComponent(fromDate)}&ToDate=${encodeURIComponent(toDate)}&preview=true`;
        const toUrl = u => (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(u) : u;
        window.open(toUrl(url), '_blank');
    }

    function downloadPdf() {
        const company = getFilterVal('fCo') || '';
        const branch = getFilterVal('fBr') || '';
        const accountHead = getAccountHeadValue();
        const fromDate = getFromDateIso() || '';
        const toDate = getToDateIso() || '';

        const url = `/GeneralLedgerReport/ExportPdf?CompanyCode=${encodeURIComponent(company)}&BranchCode=${encodeURIComponent(branch)}&GeneralLedgerCodeNo=${encodeURIComponent(accountHead)}&FromDate=${encodeURIComponent(fromDate)}&ToDate=${encodeURIComponent(toDate)}`;
        const toUrl = u => (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(u) : u;
        window.location.href = toUrl(url);
    }

    function onCompanyChange() {
        const companyCode = getFilterVal('fCo');
        $.getJSON('/GeneralLedgerReport/GetBranches', { companyCode: companyCode }, function (branches) {
            const $b = $('#fBr');
            $b.empty();
            $b.append('<option value="All">All Branches</option>');
            if (branches && branches.length > 0) {
                branches.forEach(function (br) {
                    $b.append(`<option value="${esc(br.code)}">${esc(br.name)}</option>`);
                });
            }
            if (typeof window.reinitCustomDropdownById === 'function') {
                window.reinitCustomDropdownById('fBr');
            }
            loadReport();
        });
    }

    function resetFilters() {
        const firstCo = $('#fCo option:first').val();
        if (firstCo) $('#fCo').val(firstCo);
        $('#fBr').val('All');
        $('#fAcc').val('All');

        if (typeof window.reinitCustomDropdownById === 'function') {
            window.reinitCustomDropdownById('fCo');
            window.reinitCustomDropdownById('fBr');
            window.reinitCustomDropdownById('fAcc');
        } else if (typeof window.setCustomDropdownValue === 'function') {
            window.setCustomDropdownValue('fAcc', 'All', 'All Account Heads');
        }

        setQuickRangeDropdownValue('3m');
        const defaultDates = calculateQuickRange('3m');
        if (defaultDates) {
            isQuickRangeApplying = true;
            if (fpFrom) {
                fpFrom.setDate(defaultDates.from, false);
            } else {
                $('#fFrom').val(defaultDates.from);
            }

            if (fpTo) {
                fpTo.setDate(defaultDates.to, false);
                if (fpFrom) fpTo.set('minDate', defaultDates.from);
            } else {
                $('#fTo').val(defaultDates.to);
            }
            isQuickRangeApplying = false;
        }

        loadReport();
    }

    window.resetFilters = resetFilters;

    $(document).ready(function () {
        if (typeof window.initCustomDropdowns === 'function') {
            window.initCustomDropdowns('#rf', false);
        }

        initDatePickers();
        setQuickRangeDropdownValue('3m');

        // Automatic update on any filter change
        $('#fCo').on('change', onCompanyChange);
        $('#fBr, #fAcc').on('change', loadReport);
        $('#filterQuickRange').on('change', function () {
            applyQuickRange($(this).val());
        });

        // Delegated clicks for custom-select-2 dropdown options
        $(document).on('click', '.custom-dd-option, .custom-dd-item, .custom-dd-tag-remove, .custom-dd-clear, .custom-dd-select-all', function () {
            var $wrap = $(this).closest('.custom-dd-wrapper');
            var origId = $wrap.prev('select').attr('id');
            setTimeout(function () {
                if (origId === 'filterQuickRange') {
                    var code = $('#filterQuickRange').val();
                    if (code) {
                        applyQuickRange(code);
                    }
                } else if (origId === 'fCo') {
                    onCompanyChange();
                } else if (origId === 'fBr' || origId === 'fAcc') {
                    loadReport();
                }
            }, 40);
        });

        // Delegated clicks for clear (X) buttons on custom dropdowns
        $(document).on('click', '.custom-dd-clear-icon, .custom-dd-clear', function () {
            var $wrap = $(this).closest('.custom-dd-wrapper');
            var origId = $wrap.prev('select').attr('id');
            setTimeout(function () {
                if (origId === 'filterQuickRange') {
                    setQuickRangeDropdownValue('custom');
                } else if (origId === 'fCo') {
                    onCompanyChange();
                } else if (origId === 'fBr' || origId === 'fAcc') {
                    loadReport();
                }
            }, 40);
        });

        $('#fFrom, #fTo').on('change', loadReport);
        $(document).on('change', '.flatpickr-input', loadReport);

        // Reset Filters button
        $('#btnResetFilters').on('click', resetFilters);

        // Table Pagination Controls
        $('#glPageSize').on('change', function () {
            pageSize = $(this).val();
            currentPage = 1;
            renderPage();
        });

        $('#btnPageFirst').on('click', function () {
            if (currentPage > 1) {
                currentPage = 1;
                renderPage();
            }
        });

        $('#btnPagePrev').on('click', function () {
            if (currentPage > 1) {
                currentPage--;
                renderPage();
            }
        });

        $('#btnPageNext').on('click', function () {
            const totalItems = currentItems.length;
            const effectivePageSize = pageSize === 'all' ? totalItems : parseInt(pageSize, 10);
            const totalPages = effectivePageSize > 0 ? Math.max(1, Math.ceil(totalItems / effectivePageSize)) : 1;
            if (currentPage < totalPages) {
                currentPage++;
                renderPage();
            }
        });

        $('#btnPageLast').on('click', function () {
            const totalItems = currentItems.length;
            const effectivePageSize = pageSize === 'all' ? totalItems : parseInt(pageSize, 10);
            const totalPages = effectivePageSize > 0 ? Math.max(1, Math.ceil(totalItems / effectivePageSize)) : 1;
            if (currentPage < totalPages) {
                currentPage = totalPages;
                renderPage();
            }
        });

        // Export Dropdown Action
        $('#glExportAction').on('change', function () {
            const act = $(this).val();
            $(this).val(''); // Reset selection for next use

            if (act === 'p') {
                previewPdf();
            } else if (act === 'pdf') {
                downloadPdf();
            } else if (act === 'x') {
                exportExcel();
            }
        });

        // Initial Load
        loadReport();
    });

})();
