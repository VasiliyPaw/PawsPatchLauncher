#ifndef PAWS_RIVER_LIMITS_H
#define PAWS_RIVER_LIMITS_H

/* Lobby dimensions are twice the terrain grid dimensions. */
static int river_limit_for_map_size(int width, int height)
{
    int short_side = width < height ? width : height;
    if (short_side < 640)
        return 1;
    if (short_side < 1024)
        return 2;
    return short_side <= 1536 ? 3 : 4;
}

#endif
