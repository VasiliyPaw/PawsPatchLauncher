#ifndef PAW_SMOOTH_SCROLL_H
#define PAW_SMOOTH_SCROLL_H

typedef struct {
    float position, target, limit;
    unsigned clock;
    int displayed;
} SmoothScroll;

static void scroll_bounds(SmoothScroll *scroll, float content, float viewport)
{
    scroll->limit = content > viewport ? content - viewport : 0;
    scroll->position = 0;
    scroll->target = 0;
    scroll->clock = 0;
    scroll->displayed = -1;
}

static void scroll_wheel(SmoothScroll *scroll, int delta, float increment)
{
    float target = scroll->target - ((float)delta / 120) * increment;
    scroll->target = target < 0 ? 0 : target > scroll->limit ? scroll->limit : target;
}

static int scroll_frame(SmoothScroll *scroll, unsigned time)
{
    float difference = scroll->target - scroll->position;
    unsigned elapsed = scroll->clock ? time - scroll->clock : 16;
    int display;
    scroll->clock = time;
    if (elapsed > 32)
        elapsed = 32;
    if (difference > .5f || difference < -.5f)
        scroll->position += difference * ((float)elapsed / (64 + elapsed));
    else
        scroll->position = scroll->target;
    display = (int)(scroll->position + .5f);
    if (display == scroll->displayed)
        return 0;
    scroll->displayed = display;
    return 1;
}

#endif
