/**
 * Balance Sheet Report
 * Matching School ERP Mockup Design & Two-Column Grid
 */

(function () {
    'use strict';

    let fpFrom = null;
    let fpTo = null;
    let isQuickRangeApplying = false;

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
    const sg = n => n < 0 ? '(' + fmt(Math.abs(n)) + ')' : fmt(n);
    const esc = s => String(s ?? '').replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
    const card = (l, v, s, c) => `<div class="kpi-card ${c || ''}"><span>${l}</span><div class="big">${v}</div>${s ? `<small>${s}</small>` : ''}</div>`;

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
                }
            });
        }
    }

    function loadReport() {
        const company = getFilterVal('fCo');
        const branch = getFilterVal('fBr');
        const fromDate = $('#fFrom').val();
        const toDate = $('#fTo').val();

        $.ajax({
            url: '/BalanceSheet/GetReport',
            type: 'GET',
            data: {
                CompanyCode: company,
                BranchCode: branch,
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
                renderEmpty('An error occurred while loading the balance sheet.');
            }
        });
    }

    function render(d) {
        // Subtitle and headers
        if (d.companyName) {
            $('#coName').text(d.companyName + ' · Amounts in Bangladeshi Taka (৳)');
            $('#pheadCo').text(d.companyName);
        }
        $('#pheadSub').text(`As at ${d.toDateFormatted} · ${d.branchName || 'All branches'}`);

        // 4 KPI Summary Cards matching Mockup
        const cardsHtml =
            card('Total assets', taka(d.totalAssets)) +
            card('Total liabilities', taka(d.totalLiabilities)) +
            card('Equity (incl. surplus)', taka(d.totalEquity)) +
            card('Balance check', d.balanceCheckLabel, d.balanceCheckSub, d.balanceCheckClass);

        $('#c-bs').html(cardsHtml);

        // Assets Table Body
        const assetsTbody = $('#bsAssetsTableBody');
        assetsTbody.empty();

        if (d.assetsItems && d.assetsItems.length > 0) {
            d.assetsItems.forEach(function (row) {
                const rowClass = row.level === 2 ? 'l2' : (row.level === 3 ? 'l3' : 'lf');
                const text = row.displayText || row.name;
                assetsTbody.append(`<tr class="${rowClass}"><td>${esc(text)}</td><td class="num">${sg(row.amount)}</td></tr>`);
            });
            assetsTbody.append(`<tr class="tot"><td>Total Assets</td><td class="num">${sg(d.totalAssetsAmount)}</td></tr>`);
        } else {
            assetsTbody.append(`<tr><td colspan="2" class="empty-state">No asset accounts found.</td></tr>`);
        }

        // Equities & Liabilities Table Body
        const liabTbody = $('#bsLiabilitiesTableBody');
        liabTbody.empty();

        if (d.equitiesAndLiabilitiesItems && d.equitiesAndLiabilitiesItems.length > 0) {
            d.equitiesAndLiabilitiesItems.forEach(function (row) {
                let rowClass = row.level === 2 ? 'l2' : (row.level === 3 ? 'l3' : 'lf');
                if (row.isHighlighted) rowClass += ' highlighted';
                const text = row.displayText || row.name;
                liabTbody.append(`<tr class="${rowClass}"><td>${esc(text)}</td><td class="num">${sg(row.amount)}</td></tr>`);
            });
            liabTbody.append(`<tr class="tot"><td>Total Equities & Liabilities</td><td class="num">${sg(d.totalEquitiesAndLiabilitiesAmount)}</td></tr>`);
        } else {
            liabTbody.append(`<tr><td colspan="2" class="empty-state">No liability or equity accounts found.</td></tr>`);
        }
    }

    function renderEmpty(msg) {
        $('#c-bs').html(
            card('Total assets', '৳ 0.00') +
            card('Total liabilities', '৳ 0.00') +
            card('Equity (incl. surplus)', '৳ 0.00') +
            card('Balance check', '✔ Balanced', 'Assets = Equities & Liabilities', 'ok')
        );
        $('#bsAssetsTableBody').html(`<tr><td colspan="2" class="empty-state">${esc(msg)}</td></tr>`);
        $('#bsLiabilitiesTableBody').html(`<tr><td colspan="2" class="empty-state">${esc(msg)}</td></tr>`);
    }

    function previewPdf() {
        const company = getFilterVal('fCo') || '';
        const branch = getFilterVal('fBr') || '';
        const fromDate = $('#fFrom').val() || '';
        const toDate = $('#fTo').val() || '';

        const url = `/BalanceSheet/ExportPdf?CompanyCode=${encodeURIComponent(company)}&BranchCode=${encodeURIComponent(branch)}&FromDate=${encodeURIComponent(fromDate)}&ToDate=${encodeURIComponent(toDate)}&preview=true`;
        const toUrl = u => (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(u) : u;
        window.open(toUrl(url), '_blank');
    }

    function downloadPdf() {
        const company = getFilterVal('fCo') || '';
        const branch = getFilterVal('fBr') || '';
        const fromDate = $('#fFrom').val() || '';
        const toDate = $('#fTo').val() || '';

        const url = `/BalanceSheet/ExportPdf?CompanyCode=${encodeURIComponent(company)}&BranchCode=${encodeURIComponent(branch)}&FromDate=${encodeURIComponent(fromDate)}&ToDate=${encodeURIComponent(toDate)}`;
        const toUrl = u => (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(u) : u;
        window.location.href = toUrl(url);
    }

    function exportExcel() {
        const company = getFilterVal('fCo') || '';
        const branch = getFilterVal('fBr') || '';
        const fromDate = $('#fFrom').val() || '';
        const toDate = $('#fTo').val() || '';

        const url = `/BalanceSheet/ExportExcel?CompanyCode=${encodeURIComponent(company)}&BranchCode=${encodeURIComponent(branch)}&FromDate=${encodeURIComponent(fromDate)}&ToDate=${encodeURIComponent(toDate)}`;
        const toUrl = u => (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(u) : u;
        window.location.href = toUrl(url);
    }

    function onCompanyChange() {
        const companyId = getFilterVal('fCo');
        $.getJSON('/BalanceSheet/GetBranches', { companyId: companyId }, function (branches) {
            const $b = $('#fBr');
            $b.empty();
            $b.append('<option value="All">All Branches</option>');
            if (branches && branches.length > 0) {
                branches.forEach(function (br) {
                    $b.append(`<option value="${esc(br.code)}">${esc(br.name)}</option>`);
                });
            }
            $b.val('All');
            if (typeof window.reinitCustomDropdownById === 'function') {
                window.reinitCustomDropdownById('fBr');
            }
            loadReport();
        });
    }

    function resetFilters() {
        $('#fCo').prop('selectedIndex', 0);
        $('#fBr').val('All');

        if (typeof window.reinitCustomDropdownById === 'function') {
            window.reinitCustomDropdownById('fCo');
            window.reinitCustomDropdownById('fBr');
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

    $(document).ready(function () {
        if (typeof window.initCustomDropdowns === 'function') {
            window.initCustomDropdowns('#rf', false);
        }

        initDatePickers();

        $('#fCo').on('change', onCompanyChange);
        $('#fBr').on('change', loadReport);
        $('#filterQuickRange').on('change', function () {
            applyQuickRange($(this).val());
        });

        // Delegated clicks for custom-select-2 dropdown options
        $(document).on('click', '.custom-dd-option, .custom-dd-item', function () {
            var $wrap = $(this).closest('.custom-dd-wrapper');
            var origId = $wrap.prev('select').attr('id');
            if (origId === 'filterQuickRange') {
                setTimeout(function () {
                    var code = $('#filterQuickRange').val();
                    if (code) {
                        applyQuickRange(code);
                    }
                }, 30);
            }
        });
        $('#btnResetFilters').on('click', resetFilters);

        $('#bsExportAction').on('change', function () {
            const val = $(this).val();
            if (val === 'p') {
                previewPdf();
            } else if (val === 'pdf') {
                downloadPdf();
            } else if (val === 'x') {
                exportExcel();
            }
            $(this).val('');
        });

        loadReport();
    });

})();
