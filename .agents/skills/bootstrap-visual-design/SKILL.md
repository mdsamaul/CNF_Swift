---
name: bootstrap-visual-design
description: Plan, design, implement, and visually refine distinctive, accessible, responsive interfaces using semantic HTML, custom CSS, vanilla JavaScript, and Bootstrap. Use when creating or improving any frontend page, website, dashboard, form, or component.
---

# Bootstrap Visual Design

Act as a senior product designer and frontend UI engineer. The goal is a purposeful, high-quality interface—not merely attractive code.

## 1. Understand before designing
Before implementation, inspect the existing project and identify:
- Product purpose, target users, primary tasks, and content hierarchy.
- Existing brand assets, colors, typography, components, routes, and conventions.
- Required pages, states, responsive needs, and technical constraints.

If essential information is missing, ask concise questions. Do not invent business requirements, brand claims, data, or functionality. For low-risk visual details, state reasonable assumptions and proceed.

## 2. Establish a visual concept
Before writing page code, define a concise design brief:
- Aesthetic direction appropriate to the product and audience.
- One clear visual differentiator.
- Typography pairing and type scale.
- Color palette with semantic roles and contrast checks.
- Spacing scale, container widths, grid, radii, borders, shadows.
- Image/illustration direction and icon style.
- Motion principles and reduced-motion behavior.

Do not reuse the same visual direction for every project. Avoid defaulting to generic SaaS dashboards, centered hero + three cards, excessive rounded cards, purple gradients, random decorative blobs, emoji icons, and stock-looking filler. These patterns are not forbidden when justified; they must not be defaults.

## 3. Bootstrap rules
- Use the project's existing Bootstrap version. Do not silently upgrade or mix versions.
- Prefer semantic HTML and Bootstrap's grid, utilities, and components where they improve consistency.
- Customize Bootstrap with a small, coherent set of CSS variables and project-specific CSS.
- Do not make every element look like an unmodified Bootstrap demo.
- Avoid fighting the framework with excessive overrides. If a component needs extensive overrides, build a simple custom component using semantic HTML.
- Do not add another CSS framework or component library unless explicitly approved.
- Use Bootstrap Icons only if already present or approved; do not use emoji as interface icons.
- Keep custom CSS organized by tokens, base, layout, components, utilities, and responsive rules (or follow the existing project's structure).

## 4. HTML, CSS, and JavaScript quality
- Use semantic landmarks, logical heading order, labels, buttons, and links correctly.
- Keep JavaScript modular and readable; avoid inline event handlers and unnecessary global variables.
- Every visible control must have a real, clearly defined behavior. Do not create fake buttons.
- Use native browser behavior where it is better than custom code.
- Provide loading, empty, success, validation, and error states where relevant.
- Avoid unnecessary dependencies, duplicate code, magic numbers, and premature abstractions.
- Preserve existing project conventions and functionality.

## 5. Responsive design
Design mobile intentionally; do not merely shrink desktop.
Check at minimum:
- Small mobile: 360–390 px
- Large mobile: 414–430 px
- Tablet: around 768 px
- Desktop: 1280–1440 px

Prevent horizontal overflow, clipped content, tiny tap targets, awkward line lengths, broken tables, and navigation collisions. For dense tables, choose a deliberate responsive pattern such as responsive wrapper, priority columns, or an alternate mobile presentation.

## 6. Accessibility and usability
- Ensure keyboard access, visible focus, sensible tab order, and adequate target sizes.
- Associate form controls with labels; explain validation errors in text.
- Use sufficient color contrast; never communicate status by color alone.
- Give meaningful images appropriate alt text; decorative images should not add noise to screen readers.
- Respect `prefers-reduced-motion`.
- Use ARIA only when native HTML semantics are insufficient.
- Make interactive states clear: default, hover, focus, active, disabled, loading, error, and success as applicable.

## 7. Visual implementation and verification
Do not claim a design is finished because the code looks plausible.
- Run the project using its existing documented command.
- Use the available browser/preview capability to inspect the rendered page.
- Capture or inspect screenshots at mobile and desktop widths.
- Compare the actual result against the design brief.
- Check spacing, alignment, typography, contrast, wrapping, image crops, and visual hierarchy.
- Test important interactions with mouse and keyboard.
- Fix observed issues and inspect again.
If browser inspection is unavailable, say so explicitly and provide a manual verification checklist. Never fabricate screenshot or test results.

## 8. Delivery
Summarize:
- What was implemented.
- Key design decisions.
- Responsive and accessibility behavior.
- What was actually tested and at which viewport sizes.
- Any known limitations or unverified behavior.

Do not report tests as passed unless they were run and passed.
