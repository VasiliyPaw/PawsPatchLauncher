#ifndef PAW_RECRUIT_PAGE_BOUNDS_H
#define PAW_RECRUIT_PAGE_BOUNDS_H

typedef struct {
    unsigned first, capacity, total;
} CandidatePage;

static int candidate_page_has_next(CandidatePage page)
{
    return page.capacity && page.first < page.total &&
           page.capacity < page.total - page.first;
}

static void advance_candidate_pages(CandidatePage *regular, CandidatePage *builders)
{
    if (!candidate_page_has_next(*regular) && !candidate_page_has_next(*builders))
        return;
    /* An exhausted column stays empty on the next page. Keep equal page
       indices so one step back restores both columns' previous contents. */
    regular->first += regular->capacity;
    builders->first += builders->capacity;
}

#endif
