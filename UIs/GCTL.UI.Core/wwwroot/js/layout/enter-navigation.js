/**
 * GCTL Framework - Global Dynamic Enter Key Form Navigation
 * Allows pressing Enter on input fields to automatically advance to the next field in the form.
 *
 * Rules:
 *  - Dynamic: Works automatically on forms, AJAX partials, modals, and dynamic tables.
 *  - Textarea: Shift + Enter inserts a line break. Enter alone moves to the next field.
 *  - Buttons: Pressing Enter on buttons triggers their normal click/action.
 *  - Non-interference: Forms with custom Enter handling (e.g. #VoucherEntryForm, data-custom-enter="true")
 *    or inputs with data-prevent-enter-next="true" / e.defaultPrevented are untouched.
 */
(function (window, document, $) {
    'use strict';

    var GctlEnterNavigation = {
        enabled: true,

        /**
         * Determine if the key event should be ignored.
         */
        shouldIgnore: function (e, el) {
            // Only care about Enter key
            if (e.key !== 'Enter' && e.keyCode !== 13) {
                return true;
            }

            // If another handler already handled and prevented default, do not interfere
            if (e.defaultPrevented || (e.isDefaultPrevented && e.isDefaultPrevented())) {
                return true;
            }

            // Ignore Enter on buttons or links - allow them to execute their click
            var tag = (el.tagName || '').toLowerCase();
            var type = (el.type || '').toLowerCase();
            if (tag === 'button' || ['button', 'submit', 'reset', 'image'].indexOf(type) !== -1 || $(el).hasClass('btn')) {
                return true;
            }

            // Ignore if explicitly opted out
            if ($(el).attr('data-prevent-enter-next') === 'true' ||
                $(el).attr('data-enter-ignore') === 'true' ||
                $(el).hasClass('no-enter-next')) {
                return true;
            }

            // Ignore if inside an open Select2 search box (Select2 needs Enter to select)
            if ($(el).hasClass('select2-search__field') || $('.select2-container--open').length > 0 && $(el).closest('.select2-container').length > 0) {
                return true;
            }

            // Check if parent form explicitly disables global enter navigation
            var $form = $(el).closest('form, [data-enter-form], .entry-layout, .form-container, .modal-content');
            if ($form.length) {
                if ($form.attr('data-enter-nav') === 'false' ||
                    $form.attr('data-custom-enter') === 'true' ||
                    $form.hasClass('no-enter-nav') ||
                    $form.is('#VoucherEntryForm')) { // Form with its own Enter handling
                    return true;
                }
            }

            return false;
        },

        /**
         * Find the logical form/container for the element.
         */
        getContainer: function (el) {
            // First look for standard <form>
            var form = el.closest('form');
            if (form) return form;

            // Look for modal content if inside a modal
            var modal = el.closest('.modal-content, .modal-body');
            if (modal) return modal;

            // Look for designated single-screen entry container
            var container = el.closest('[data-enter-form], .entry-layout, .form-container, .card-b, .card-body');
            if (container) return container;

            // Fallback to body or document
            return document;
        },

        /**
         * Get all focusable, editable fields in DOM order within the container.
         */
        getFocusable: function (container) {
            if (!container) return [];

            var selector = 'input:not([type="hidden"]):not([type="button"]):not([type="submit"]):not([type="reset"]):not([type="image"]), select, textarea';
            var all = Array.prototype.slice.call(container.querySelectorAll(selector));
            var seenRadioNames = {};

            return all.filter(function (el) {
                // Must be enabled and not read-only
                if (el.disabled || el.readOnly) return false;

                // Skip tabindex="-1" (hidden helper controls)
                if (el.getAttribute('tabindex') === '-1') return false;

                // Skip elements explicitly ignored
                if ($(el).attr('data-enter-ignore') === 'true' || $(el).hasClass('no-enter-next')) return false;

                // Must be visible
                var $el = $(el);
                if (!$el.is(':visible') || el.offsetWidth <= 0 || el.offsetHeight <= 0) {
                    return false;
                }

                // For radio button groups, only include the checked one or the first one
                if (el.type === 'radio' && el.name) {
                    if (seenRadioNames[el.name]) return false;
                    seenRadioNames[el.name] = true;
                }

                return true;
            });
        },

        /**
         * Move focus to the next field in the container.
         */
        focusNext: function (currentEl) {
            var container = this.getContainer(currentEl);
            var focusables = this.getFocusable(container);
            var index = focusables.indexOf(currentEl);

            if (index === -1) {
                // In case currentEl was a select2 or custom wrapper, try finding closest match
                for (var i = 0; i < focusables.length; i++) {
                    if (focusables[i] === currentEl || $.contains(focusables[i], currentEl)) {
                        index = i;
                        break;
                    }
                }
            }

            if (index !== -1 && index < focusables.length - 1) {
                var next = focusables[index + 1];
                this.focusElement(next);
                return true;
            } else if (index === focusables.length - 1) {
                // Reached the last input in the form: focus the primary action / save button if available
                var saveBtn = container.querySelector('button[type="submit"], #btnSave, button[id*="Save"], button[id*="save"], .btn-save, .btn-primary:not([disabled])');
                if (saveBtn && $(saveBtn).is(':visible') && !saveBtn.disabled) {
                    saveBtn.focus();
                    return true;
                }
            }

            return false;
        },

        /**
         * Focus an element smoothly, handling Flatpickr, Select2, and standard inputs.
         */
        focusElement: function (el) {
            if (!el) return;
            var $el = $(el);

            // 1. Select2 control
            if ($el.hasClass('select2-hidden-accessible')) {
                var $s2 = $el.next('.select2-container');
                if ($s2.length) {
                    $s2.find('.select2-selection').focus();
                    return;
                }
            }

            // 2. Flatpickr control
            if (el._flatpickr && el._flatpickr.altInput) {
                $(el._flatpickr.altInput).focus();
                return;
            }

            // 3. Standard focus
            el.focus();

            // Auto-select text if it is a text-like input
            var type = (el.type || '').toLowerCase();
            if (typeof el.select === 'function' && ['text', 'number', 'search', 'email', 'tel', 'url'].indexOf(type) !== -1) {
                try {
                    el.select();
                } catch (e) { }
            }
        },

        /**
         * Initialize the delegated keydown listener.
         */
        init: function () {
            var self = this;

            // Delegated keydown listener on document ensures all dynamic forms are covered
            $(document).on('keydown.gctlEnterNav', 'input, select, textarea', function (e) {
                if (!self.enabled) return;

                var el = this;

                // Special handling for textarea
                if ((el.tagName || '').toLowerCase() === 'textarea') {
                    // Shift + Enter: Allow line break (standard behavior)
                    if (e.shiftKey) {
                        return;
                    }
                    // Enter alone: Move to the next field
                    if (e.key === 'Enter' || e.keyCode === 13) {
                        if (self.shouldIgnore(e, el)) return;
                        e.preventDefault();
                        self.focusNext(el);
                        return;
                    }
                    return;
                }

                // Standard input / select
                if (e.key === 'Enter' || e.keyCode === 13) {
                    if (self.shouldIgnore(e, el)) return;
                    e.preventDefault();
                    self.focusNext(el);
                }
            });

            console.log('[GctlEnterNavigation] Global Enter navigation initialized.');
        }
    };

    // Auto-init on document ready
    $(function () {
        GctlEnterNavigation.init();
    });

    // Expose globally
    window.GctlEnterNavigation = GctlEnterNavigation;

})(window, document, jQuery);
