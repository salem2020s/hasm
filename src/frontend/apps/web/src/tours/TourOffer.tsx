import { useI18n, contentLanguageOf } from "@hasm/ui";
import { useLearningSettings } from "../learning/settings";
import { useTours } from "./TourContext";

/**
 * A quiet, dismissible offer at the top of a page that has a walkthrough the user has not dismissed yet. It is optional ("Not now" dismisses it for good; the Help menu still restarts the tour)
 * and it takes no action on its own. Nothing is recorded except the dismissed tour id.
 */
export function TourOffer() {
  const { t, locale } = useI18n();
  const tours = useTours();
  const { settings } = useLearningSettings();
  // First-visit walkthrough suggestions are the user's own choice (UI slice 6a, off by default): with it off nothing is offered, loaded or subscribed. The Help menu stays available on request.
  if (!settings.firstVisit || !tours || tours.active) return null;
  const tour = tours.available.find((x) => !tours.isDismissed(x.id));
  if (!tour) return null;
  const lang = contentLanguageOf(locale) === "en" ? "en" : "ar";
  return (
    <div className="tour-offer" role="region" aria-label={t("tour.offer_label")} data-testid="tour-offer">
      <span>{t("tour.offer", { title: tour.title[lang] })}</span>
      <button type="button" className="primary" onClick={(e) => tours.start(tour.id, e.currentTarget)}>{t("tour.show")}</button>
      <button type="button" className="ghost" onClick={() => tours.dismiss(tour.id)}>{t("tour.not_now")}</button>
    </div>
  );
}
