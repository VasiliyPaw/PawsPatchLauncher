#ifndef PAW_TOOLTIP_FONT_READINESS_H
#define PAW_TOOLTIP_FONT_READINESS_H

#include <wchar.h>

typedef int (*TooltipFontReady)(const wchar_t *id);

#define TOOLTIP_TITLE_FONT L"paws_tip_title"
#define TOOLTIP_BODY_FONT L"paws_tip_body"
#define TOOLTIP_DETAIL_FONT L"paws_tip_detail"
#define TOOLTIP_SMALL_FONT L"small"
#define TOOLTIP_TINY_FONT L"tiny"
#define TOOLTIP_FONT_TAG(id) L"<Font=" id L">"

typedef struct {
    const wchar_t *title;
    const wchar_t *body;
    const wchar_t *detail;
    const wchar_t *native;
} TooltipFonts;

static TooltipFonts tooltip_fonts(TooltipFontReady font_ready)
{
    const wchar_t *small = font_ready(TOOLTIP_SMALL_FONT) ? TOOLTIP_FONT_TAG(TOOLTIP_SMALL_FONT) : NULL;
    const wchar_t *tiny = font_ready(TOOLTIP_TINY_FONT) ? TOOLTIP_FONT_TAG(TOOLTIP_TINY_FONT) : NULL;
    const wchar_t *title = font_ready(TOOLTIP_TITLE_FONT) ? TOOLTIP_FONT_TAG(TOOLTIP_TITLE_FONT) : NULL;
    const wchar_t *body = font_ready(TOOLTIP_BODY_FONT) ? TOOLTIP_FONT_TAG(TOOLTIP_BODY_FONT) : NULL;
    const wchar_t *detail = font_ready(TOOLTIP_DETAIL_FONT) ? TOOLTIP_FONT_TAG(TOOLTIP_DETAIL_FONT) : NULL;
    const wchar_t *native = tiny ? tiny : small;
    const wchar_t *any = body ? body : (title ? title : detail);
    TooltipFonts fonts;
    fonts.title = title ? title : (small ? small : (tiny ? tiny : any));
    fonts.body = body ? body : (native ? native : any);
    fonts.detail = detail ? detail : (native ? native : any);
    fonts.native = native ? native : any;
    return fonts;
}

#endif
