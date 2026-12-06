-- 星辉幼龙
local s,id=GetID()
function s.initial_effect(c)
    local e=Effect.CreateEffect(c);e:SetCategory(CATEGORY_TOHAND|CATEGORY_SEARCH)
    e:SetType(EFFECT_TYPE_SINGLE|EFFECT_TYPE_TRIGGER_O);e:SetCode(EVENT_SUMMON_SUCCESS)
    e:SetTarget(s.target);e:SetOperation(s.operation);c:RegisterEffect(e)
end
function s.filter(c) return c:IsSetCard(0x0a01) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand() end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
    if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
    Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.operation(e,tp,eg,ep,ev,re,r,rp)
    Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND);local g=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_DECK,0,1,1,nil)
    if #g>0 then Duel.SendtoHand(g,nil,REASON_EFFECT);Duel.ConfirmCards(1-tp,g) end
end
