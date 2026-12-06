#include <assert.h>
#include <stdio.h>
#include <wchar.h>
#include "font_readiness.h"
#include "tooltip_text.h"

static const wchar_t *ids[] = {TOOLTIP_TITLE_FONT, TOOLTIP_BODY_FONT,
                               TOOLTIP_DETAIL_FONT, TOOLTIP_SMALL_FONT, TOOLTIP_TINY_FONT};
enum FontState { MISSING_DEFINITION, MISSING_HANDLE, HANDLE_UNREADABLE, READY };
static enum FontState fonts[5];

static int mock_font_ready(const wchar_t *id)
{
    unsigned index;
    for (index = 0; index < 5; ++index)
        if (wcscmp(id, ids[index]) == 0)
            return fonts[index] == READY;
    assert(!"Unexpected font ID");
    return 0;
}

static int ready_tag(const wchar_t *tag)
{
    wchar_t current[40];
    unsigned index;
    for (index = 0; index < 5; ++index) {
        swprintf(current, L"<Font=%ls>", ids[index]);
        if (wcscmp(tag, current) == 0)
            return fonts[index] == READY;
    }
    return 0;
}

int main(void)
{
    wchar_t labels[][160] = {L"Staff", L"Staff"};
    const wchar_t *hints[] = {L"Poison", L"Heal"};
    TooltipFonts selection;
    unsigned index, mask;
    int state;
    unsigned checks = 0;
    for (mask = 0; mask < 32; ++mask) {
        for (index = 0; index < 5; ++index)
            fonts[index] = (mask & (1u << index)) ? READY : MISSING_DEFINITION;
        selection = tooltip_fonts(mock_font_ready);
        if (mask) {
            assert(ready_tag(selection.title) && ready_tag(selection.body));
            assert(ready_tag(selection.detail) && ready_tag(selection.native));
            if (mask & 1) assert(wcscmp(selection.title, TOOLTIP_FONT_TAG(TOOLTIP_TITLE_FONT)) == 0);
            if (mask & 2) assert(wcscmp(selection.body, TOOLTIP_FONT_TAG(TOOLTIP_BODY_FONT)) == 0);
            if (mask & 4) assert(wcscmp(selection.detail, TOOLTIP_FONT_TAG(TOOLTIP_DETAIL_FONT)) == 0);
            if (mask & 16) assert(wcscmp(selection.native, TOOLTIP_FONT_TAG(TOOLTIP_TINY_FONT)) == 0);
        } else {
            assert(!selection.title && !selection.body && !selection.detail && !selection.native);
        }
        ++checks;
    }
    for (index = 0; index < 5; ++index) {
        for (state = MISSING_DEFINITION; state <= HANDLE_UNREADABLE; ++state) {
            fonts[index] = state;
            selection = tooltip_fonts(mock_font_ready);
            assert(ready_tag(selection.title) && ready_tag(selection.body));
            assert(ready_tag(selection.detail) && ready_tag(selection.native));
            if (index == 0) assert(wcscmp(selection.title, TOOLTIP_FONT_TAG(TOOLTIP_SMALL_FONT)) == 0);
            if (index == 1) assert(wcscmp(selection.body, TOOLTIP_FONT_TAG(TOOLTIP_TINY_FONT)) == 0);
            if (index == 2) assert(wcscmp(selection.detail, TOOLTIP_FONT_TAG(TOOLTIP_TINY_FONT)) == 0);
            if (index == 4) assert(wcscmp(selection.native, TOOLTIP_FONT_TAG(TOOLTIP_SMALL_FONT)) == 0);
            ++checks;
        }
        fonts[index] = READY;
        ++checks;
    }
    assert(!*unique_local_hint(L"Staff", labels, hints, 2));
    hints[1] = L"Poison";
    assert(wcscmp(unique_local_hint(L"Staff", labels, hints, 2), L"Poison") == 0);
    assert(!*unique_local_hint(L"Unknown", labels, hints, 2));
    assert(native_icon(28) && native_icon(29) && native_icon(128) && native_icon(159));
    assert(!native_icon(L'A') && !native_icon(0x0416));
    checks += 5;
    printf("TOOLTIP_STYLED_FONT_FALLBACK_PASS checks=%u\n", checks);
    return 0;
}
