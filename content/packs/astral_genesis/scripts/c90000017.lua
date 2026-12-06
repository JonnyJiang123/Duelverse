local s,id=GetID()
function s.initial_effect(c)
 local e=Effect.CreateEffect(c);e:SetCategory(CATEGORY_SPECIAL_SUMMON);e:SetType(EFFECT_TYPE_ACTIVATE);e:SetCode(EVENT_FREE_CHAIN);e:SetProperty(EFFECT_FLAG_CARD_TARGET);e:SetTarget(s.target);e:SetOperation(s.operation);c:RegisterEffect(e)
end
function s.filter(c,e,tp) return c:IsMonster() and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
 if chkc then return chkc:IsLocation(LOCATION_GRAVE) and s.filter(chkc,e,tp) end
 if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingTarget(s.filter,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil,e,tp) end
 Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON);local g=Duel.SelectTarget(tp,s.filter,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,1,nil,e,tp);Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,g,1,0,0)
end
function s.operation(e,tp)
 local c=Duel.GetFirstTarget();if c and c:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP) end
end
