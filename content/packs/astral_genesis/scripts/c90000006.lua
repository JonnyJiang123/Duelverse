-- 秘术魔导石像
local s,id=GetID()
function s.initial_effect(c)
    local e=Effect.CreateEffect(c);e:SetCategory(CATEGORY_DESTROY);e:SetType(EFFECT_TYPE_SINGLE|EFFECT_TYPE_TRIGGER_O)
    e:SetCode(EVENT_FLIP);e:SetProperty(EFFECT_FLAG_CARD_TARGET);e:SetTarget(s.target);e:SetOperation(s.operation);c:RegisterEffect(e)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
    if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_MZONE) end
    if chk==0 then return Duel.IsExistingTarget(nil,tp,0,LOCATION_MZONE,1,nil) end
    Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY);local g=Duel.SelectTarget(tp,nil,tp,0,LOCATION_MZONE,1,1,nil)
    Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end
function s.operation(e,tp,eg,ep,ev,re,r,rp) local c=Duel.GetFirstTarget();if c and c:IsRelateToEffect(e) then Duel.Destroy(c,REASON_EFFECT) end end
