#ifndef PAW_RECRUIT_TOOLTIP_LAYOUT_H
#define PAW_RECRUIT_TOOLTIP_LAYOUT_H

typedef struct {
    float x, y, width, height;
} TooltipRect;

typedef float (*TooltipHeight)(void *context, float width);

static float tooltip_clamp(float value, float minimum, float maximum)
{
    return value < minimum ? minimum : value > maximum ? maximum : value;
}

/* Preserve the native box if it already fits. For overflow, use the screen
   rather than the distance between its top edge and the original anchor. */
static int recruit_tooltip_fit(TooltipRect original, float screen_width, float screen_height,
                              int forward, TooltipHeight measure, void *context, TooltipRect *box)
{
    const float margin = 4;
    const float widths[] = {360, 440, 520, 640, 760, 900};
    float space_x = screen_width - 2 * margin, space_y = screen_height - 2 * margin;
    float width, height, x, y, minimum_width;
    unsigned i;

    if (!(screen_width >= 320 && screen_height >= 240 && screen_width <= 8192 &&
          screen_height <= 8192 && original.width > 0 && original.height > 0))
        return 0;
    if (original.x >= 0 && original.y >= 0 &&
        original.x + original.width <= screen_width + .5f &&
        original.y + original.height <= screen_height + .5f)
        return 0;

    minimum_width = space_x < 360 ? space_x : 360;
    width = tooltip_clamp(original.width, minimum_width, space_x);
    height = measure(context, width);
    for (i = 0; height > space_y && i < sizeof(widths) / sizeof(*widths); i++) {
        float next = tooltip_clamp(widths[i], minimum_width, space_x);
        if (next <= width)
            continue;
        width = next;
        height = measure(context, width);
    }
    if (height > space_y && width < space_x) {
        width = space_x;
        height = measure(context, width);
    }
    if (!(height > 0 && height <= space_y))
        return 0;

    x = forward ? original.x : original.x + original.width - width;
    y = forward ? original.y : original.y + original.height - height;
    box->x = tooltip_clamp(x, margin, screen_width - width - margin);
    box->y = tooltip_clamp(y, margin, screen_height - height - margin);
    box->width = width;
    box->height = height;
    return 1;
}

#endif
