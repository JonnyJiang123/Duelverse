local s,id=GetID()
function s.initial_effect(c)
 local e=Effect.CreateEffect(c);e:SetType(EFFECT_TYPE_ACTIVATE);e:SetCode(EVENT_FREE_CHAIN);e:SetProperty(EFFECT_FLAG_CARD_TARGET);e:SetTarget(s.target);e:SetOperation(s.operation);c:RegisterEffect(e)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
 if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsFaceup() end
 if chk==0 then return Duel.IsExistingTarget(Card.IsFaceup,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
 Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP);Duel.SelectTarget(tp,Card.IsFaceup,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
end
function s.operation(e) local c=Duel.GetFirstTarget();if c and c:IsFaceup() and c:IsRelateToEffect(e) then local x=Effect.CreateEffect(e:GetHandler());x:SetType(EFFECT_TYPE_SINGLE);x:SetCode(EFFECT_UPDATE_ATTACK);x:SetValue(700);x:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END);c:RegisterEffect(x) end end
